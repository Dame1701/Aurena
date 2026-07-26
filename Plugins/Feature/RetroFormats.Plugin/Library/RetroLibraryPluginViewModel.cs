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
using Avalonia.Threading;
using IconPacks.Avalonia.PhosphorIcons;
using ReactiveUI;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Events;
using RetroFormats.Plugin.Search;
using RetroFormats.Plugin.Settings;

namespace RetroFormats.Plugin.Library;

internal sealed class RetroLibraryPluginViewModel : MediaPluginViewModel
{

    // The unified Scan tab's PluginName, used to navigate there from the empty-state scan prompt.
    private const string ScanPluginName = "Scan";
    private readonly IAudioPlayService _audioPlayService;
    private readonly RetroCollectionLoader _collectionLoader;
    private readonly IReadOnlyList<ICollectionContextAction> _collectionActions;
    private readonly VirtualizingItemsSource<RetroCollectionSummary, RetroCollectionViewModel, RetroCollectionId>
        _collections;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly RetroSearchResultsViewModel _searchResults;
    private readonly RetroFormatsSettings _settings;
    private readonly RetroTrackListViewModel _trackListViewModel;

    public RetroLibraryPluginViewModel(
        IMemoryMessageBus messageBus,
        RetroCollectionLoader collectionLoader,
        RetroTrackListViewModel trackListViewModel,
        RetroSearchResultsViewModel searchResults,
        RetroFormatsSettings settings,
        IMediaPoolService mediaPoolService,
        IAudioPlayService audioPlayService,
        IEnumerable<ICollectionContextAction> collectionActions,
        IDispatcher dispatcher)
        : base(dispatcher)
    {
        _messageBus = messageBus;
        _collectionLoader = collectionLoader;
        _audioPlayService = audioPlayService;
        _mediaPoolService = mediaPoolService;
        _settings = settings;
        _trackListViewModel = trackListViewModel;
        _searchResults = searchResults;
        _collectionActions = collectionActions.ToList();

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

        _messageBus.SubscribeAsync<RetroSettingsChangedEvent>(OnSettingsChangedAsync);
        _messageBus.SubscribeAsync<MediaPoolsChangedEvent>(_ => RefreshHasMediaPoolAsync());

        // Empty-state shortcut: jump to the unified Scan tab and start scanning every media pool in
        // one click.
        StartScanCommand = ReactiveCommand.Create(GoToScannerAndScan);
        OpenMediaPoolsCommand = ReactiveCommand.Create(() =>
            _messageBus.Publish(new OpenEditorRequestedEvent("MediaPools")));
    }

    // Exposed as IList for the grid's ItemsSource binding; the concrete virtualizing collection is
    // held in _collections for the typed mutator calls.
    public IList Collections => _collections;

    public override IPluginDetailsViewModel DetailsViewModel => _trackListViewModel;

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
        GoToScannerAndScan();
    }

    // Scanning is centralised in the Scan tab: navigate there and ask it to start straight away.
    private void GoToScannerAndScan()
    {
        _messageBus.Publish(new RequestPluginTabChangeEvent(ScanPluginName));
        _messageBus.Publish(new StartMediaScanRequestedEvent());
    }

    protected override async Task InitialiseAsync()
    {
        await RefreshHasMediaPoolAsync();
        RequestCollections();
    }

    private async Task RefreshHasMediaPoolAsync()
    {
        var pools = await _mediaPoolService.GetAllAsync();
        await RunOnUi(() => HasMediaPool = pools.Count > 0);
    }

    private void RequestCollections()
    {
        _messageBus.Publish(new MediaLibraryRequestItemsEvent(MediaLibraryIds.RetroMediaLibraryId));
    }

    private RetroCollectionViewModel CreateCollectionViewModel(RetroCollectionSummary summary)
    {
        var vm = new RetroCollectionViewModel(summary, _collectionActions, _collectionLoader.LoadAsync);
        // Fire-and-forget: OpenCollectionAsync owns its own error handling.
        vm.SelectCommand.Subscribe(unit => { _ = OpenCollectionAsync(vm); });
        return vm;
    }

    private void OnCollectionsAdded(RetroCollectionsAddedEvent e)
    {
        OnUi(() =>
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
                _messageBus.PublishOpenCollection(trackCollection);
            }
        }
        catch (Exception ex)
        {
            OnUi(() => OperationInfo = $"Failed to open collection: {ex.Message}");
        }
    }

    // Async so the bus serialises it on this VM's lane and the refresh runs inline: two rapid settings
    // changes then complete their refresh in order rather than racing two concurrent reloads. Unlike the
    // UI-collection handlers, this work isn't confined to the dispatcher (it touches audio-domain state
    // and publishes a collection-refresh), so the serial lane is what keeps it ordered.
    private async Task OnSettingsChangedAsync(RetroSettingsChangedEvent e)
    {
        _settings.MinSubsongDurationSeconds = e.MinSubsongDurationSeconds;
        RequestCollections();
        await RefreshPlayingCollectionForFilterAsync();
    }

    // The min-subsong-duration filter changed: the collection currently playing (if it is a retro one)
    // must be re-hydrated through the new filter and handed back to the audio service, or shuffle / natural
    // advancement keeps drawing next tracks from the stale, unfiltered set. Reloads off the playing
    // collection's id — not the open track-list view — so it works even when that view isn't on screen
    // (the user is typically in the settings editor when they change this). _settings is updated above, so
    // the loader applies the new minimum. A non-retro id (e.g. an album is playing) loads nothing — no-op.
    private async Task RefreshPlayingCollectionForFilterAsync()
    {
        if (_audioPlayService.PlayingTrackCollection is not { } playing)
        {
            return;
        }

        var reloaded = await _collectionLoader.LoadAsync((RetroCollectionId)playing.CollectionId);
        if (reloaded is not null)
        {
            _messageBus.PublishCollectionRefresh(reloaded);
        }
    }
}