// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections;
using System.Reactive;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Aurena.Core.TypedIds;
using Aurena.UI;
using Aurena.UI.Common;
using Aurena.UI.Icons;
using Aurena.UI.Threading;
using Avalonia.Threading;
using Material.Icons;
using ReactiveUI;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Events;
using RetroFormats.Plugin.Scan;
using RetroFormats.Plugin.Settings;

namespace RetroFormats.Plugin.Library;

internal sealed class RetroLibraryPluginViewModel : MediaPluginViewModel
{
    private readonly VirtualizingItemsSource<RetroCollectionSummary, RetroCollectionViewModel, RetroCollectionId>
        _collections;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly RetroScanService _scanService;
    private readonly RetroFormatsSettings _settings;
    private readonly RetroTrackListViewModel _trackListViewModel;
    private readonly IDispatcher _dispatcher;

    public RetroLibraryPluginViewModel(
        IMemoryMessageBus messageBus,
        RetroScanService scanService,
        RetroScanViewModel scanViewModel,
        RetroTrackListViewModel trackListViewModel,
        IMediaPoolService mediaPoolService,
        RetroFormatsSettings settings,
        IDispatcher dispatcher)
    {
        _messageBus = messageBus;
        _scanService = scanService;
        _mediaPoolService = mediaPoolService;
        _settings = settings;
        _trackListViewModel = trackListViewModel;
        _dispatcher = dispatcher;
        ScanViewModel = scanViewModel;

        _collections = new VirtualizingItemsSource<RetroCollectionSummary, RetroCollectionViewModel, RetroCollectionId>(
            CreateCollectionViewModel, summary => summary.Id);
        _collections.CollectionChanged += (_, _) =>
        {
            this.RaisePropertyChanged(nameof(CollectionCount));
            this.RaisePropertyChanged(nameof(CollectionCountLabel));
            this.RaisePropertyChanged(nameof(HasCollections));
        };

        _messageBus.Subscribe<RetroCollectionsAddedEvent>(OnCollectionsAdded)
            .BindToApplicationLifetime();

        // Every refresh path (post-scan reload, settings change) routes back through a single
        // request → stream → reset-then-append flow, so there is one load path, not several.
        _messageBus.Subscribe<RetroLibraryLoadedEvent>(_ => RequestCollections())
            .BindToApplicationLifetime();

        _messageBus.Subscribe<RetroSettingsChangedEvent>(OnSettingsChanged)
            .BindToApplicationLifetime();

        ShowScannerCommand = ReactiveCommand.Create(() => { ShowScanner = true; });
        BackCommand = ReactiveCommand.Create(() => { ShowScanner = false; });
    }

    public RetroScanViewModel ScanViewModel { get; }

    // Exposed as IList for the grid's ItemsSource binding; the concrete virtualizing collection is
    // held in _collections for the typed mutator calls.
    public IList Collections => _collections;

    public override IPluginDetailsViewModel DetailsViewModel => _trackListViewModel;

    public bool ShowScanner
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool HasCollections => _collections.Count > 0;
    public int CollectionCount => _collections.Count;

    public string CollectionCountLabel => $"{CollectionCount} Collection{(CollectionCount == 1 ? string.Empty : "s")}";

    public ReactiveCommand<Unit, Unit> ShowScannerCommand { get; }
    public ReactiveCommand<Unit, Unit> BackCommand { get; }

    public override IconDescriptor Icon => MaterialIconKind.Chip;
    public override string FriendlyName => "Retro Modules";
    public override string PluginName => "Retro";

    public override void PerformSearch(string searchTerms)
    {
    }

    protected override void ScanForMedia()
    {
        _messageBus.Publish(new MediaLibraryScanItemsEvent(MediaLibraryIds.RetroMediaLibraryId));
    }

    protected override Task InitialiseAsync()
    {
        RequestCollections();
        return Task.CompletedTask;
    }

    private void RequestCollections()
    {
        _messageBus.Publish(new MediaLibraryRequestItemsEvent(MediaLibraryIds.RetroMediaLibraryId));
    }

    private RetroCollectionViewModel CreateCollectionViewModel(RetroCollectionSummary summary)
    {
        var vm = new RetroCollectionViewModel(summary);
        // Fire-and-forget: OpenCollectionAsync owns its own error handling.
        vm.SelectCommand.Subscribe(unit => { _ = OpenCollectionAsync(vm); });
        return vm;
    }

    private void OnCollectionsAdded(RetroCollectionsAddedEvent e)
    {
        _dispatcher.Post(() =>
        {
            // First batch resets the grid (dropping any stale tiles); later batches append in order.
            // No view models are created here — the collection materializes them lazily as the grid
            // realizes visible tiles.
            if (e.IsInitialBatch)
            {
                _collections.ResetTo(e.Collections);
            }
            else
            {
                _collections.AppendRange(e.Collections);
            }
        });
    }

    // Hydrates the opened collection's tracks on demand, then hands the fully-loaded collection to the
    // host. The grid tile only ever held a track-less summary.
    private async Task OpenCollectionAsync(RetroCollectionViewModel vm)
    {
        try
        {
            var pools = (await _mediaPoolService.GetAllAsync()).ToDictionary(p => p.Id);
            var collection = await _scanService.LoadCollectionWithTracksAsync(
                vm.Id, pools, _settings.MinSubsongDurationSeconds);
            if (collection is null)
            {
                return;
            }

            var trackCollection = new RetroTrackCollection
            {
                CollectionId = (Guid)collection.Id,
                Name = collection.CustomName ?? collection.Name,
                OrderedTracks = collection.Tracks.Cast<ITrack>().ToList(),
                SourceCollection = collection
            };
            _messageBus.Publish(new OpenCollectionEvent(trackCollection));
        }
        catch (Exception ex)
        {
            _dispatcher.Post(() => OperationInfo = $"Failed to open collection: {ex.Message}");
        }
    }

    private void OnSettingsChanged(RetroSettingsChangedEvent e)
    {
        _settings.MinSubsongDurationSeconds = e.MinSubsongDurationSeconds;
        RequestCollections();
    }
}