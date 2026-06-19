// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections;
using System.Reactive;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Aurena.Core.TypedIds;
using Aurena.UI;
using Aurena.UI.Common;
using Aurena.UI.Icons;
using Aurena.UI.Threading;
using Avalonia.Threading;
using ReactiveUI;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Events;
using RetroFormats.Plugin.Search;
using RetroFormats.Plugin.Settings;
using IconPacks.Avalonia.PhosphorIcons;

namespace RetroFormats.Plugin.Library;

internal sealed class RetroLibraryPluginViewModel : MediaPluginViewModel
{
    private readonly VirtualizingItemsSource<RetroCollectionSummary, RetroCollectionViewModel, RetroCollectionId>
        _collections;
    private readonly RetroCollectionLoader _collectionLoader;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly RetroSearchResultsViewModel _searchResults;
    private readonly RetroFormatsSettings _settings;
    private readonly RetroTrackListViewModel _trackListViewModel;
    private readonly IDispatcher _dispatcher;

    public RetroLibraryPluginViewModel(
        IMemoryMessageBus messageBus,
        RetroCollectionLoader collectionLoader,
        RetroScanViewModel scanViewModel,
        RetroTrackListViewModel trackListViewModel,
        RetroSearchResultsViewModel searchResults,
        RetroFormatsSettings settings,
        IMediaPoolService mediaPoolService,
        IDispatcher dispatcher)
    {
        _messageBus = messageBus;
        _collectionLoader = collectionLoader;
        _mediaPoolService = mediaPoolService;
        _settings = settings;
        _trackListViewModel = trackListViewModel;
        _searchResults = searchResults;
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

        _messageBus.Subscribe<RetroCollectionsAddedEvent>(OnCollectionsAdded);

        // Every refresh path (post-scan reload, settings change) routes back through a single
        // request → stream → reset-then-append flow, so there is one load path, not several.
        _messageBus.Subscribe<RetroLibraryLoadedEvent>(_ => RequestCollections());

        _messageBus.Subscribe<RetroSettingsChangedEvent>(OnSettingsChanged);
        _messageBus.SubscribeAsync<MediaPoolsChangedEvent>(_ => RefreshHasMediaPoolAsync());

        ShowScannerCommand = ReactiveCommand.Create(() => { ShowScanner = true; });
        BackCommand = ReactiveCommand.Create(() => { ShowScanner = false; });
        // Empty-state shortcut: open the scanner and kick the scan off in one click, so the user
        // doesn't have to find and press Start inside the scanner panel.
        StartScanCommand = ReactiveCommand.Create(() =>
        {
            ShowScanner = true;
            ScanViewModel.StartScanCommand.Execute().Subscribe();
        });
        OpenMediaPoolsCommand = ReactiveCommand.Create(() =>
            _messageBus.Publish(new OpenEditorRequestedEvent("MediaPools")));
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

    // Drives the empty page: without a media pool the tab points the user at the Media Pools
    // editor instead of inviting a (futile) scan.
    public bool HasMediaPool
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ReactiveCommand<Unit, Unit> ShowScannerCommand { get; }
    public ReactiveCommand<Unit, Unit> BackCommand { get; }
    public ReactiveCommand<Unit, Unit> StartScanCommand { get; }
    public ReactiveCommand<Unit, Unit> OpenMediaPoolsCommand { get; }

    public override IconDescriptor Icon => PackIconPhosphorIconsKind.Cpu;
    public override string FriendlyName => "Retro Modules";
    public override string PluginName => "Retro";

    public override bool SupportsSearch => true;
    public override ISearchResultsViewModel SearchResultsViewModel => _searchResults;

    public override void PerformSearch(string searchTerms)
    {
        _messageBus.Publish(new RetroLibrarySearchItemsEvent(MediaLibraryIds.RetroMediaLibraryId, searchTerms));
    }

    protected override void ScanForMedia()
    {
        _messageBus.Publish(new MediaLibraryScanItemsEvent(MediaLibraryIds.RetroMediaLibraryId));
    }

    protected override async Task InitialiseAsync()
    {
        await RefreshHasMediaPoolAsync();
        RequestCollections();
    }

    private async Task RefreshHasMediaPoolAsync()
    {
        var pools = await _mediaPoolService.GetAllAsync();
        await _dispatcher.InvokeAsync(() => HasMediaPool = pools.Count > 0);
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
            var trackCollection = await _collectionLoader.LoadAsync(vm.Id);
            if (trackCollection is not null)
            {
                _messageBus.Publish(new OpenCollectionEvent(trackCollection));
            }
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