// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections;
using System.Collections.Immutable;
using System.Reactive;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Extensibility;
using Aurena.UI;
using Aurena.UI.Common;
using Aurena.UI.Icons;
using Aurena.Workflow.Abstractions;
using Avalonia.Threading;
using IconPacks.Avalonia.PhosphorIcons;
using ReactiveUI;
using RetroFormats.Plugin.Badges;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Events;
using RetroFormats.Plugin.Settings;
using Serilog;

namespace RetroFormats.Plugin.Library;

internal sealed class RetroLibraryPluginViewModel : MediaLibraryPluginViewModel
{

    // The unified Scan tab's PluginName, used to navigate there from the empty-state scan prompt.
    private const string ScanPluginName = "Scan";

    // The unfiltered set of every streamed summary, kept so a filter toggle can re-narrow the grid without a
    // reload and the facet strip can offer every badge present across the whole library (not just the visible
    // tiles). _collections holds only what the current filter shows.
    private readonly List<RetroCollectionSummary> _allSummaries = [];
    private readonly IAudioPlayService _audioPlayService;
    private readonly IReadOnlyList<ICollectionContextAction> _collectionActions;
    private readonly RetroCollectionLoader _collectionLoader;
    private readonly VirtualizingItemsSource<RetroCollectionSummary, RetroCollectionViewModel, RetroCollectionId>
        _collections;
    private readonly IMemoryMessageBus _messageBus;
    private readonly RetroFormatsSettings _settings;
    private readonly RetroTrackListViewModel _trackListViewModel;
    private readonly IFolderContentRemover _folderContentRemover;
    private readonly IWorkflowEngine _workflowEngine;

    public RetroLibraryPluginViewModel(
        IMemoryMessageBus messageBus,
        RetroCollectionLoader collectionLoader,
        RetroTrackListViewModel trackListViewModel,
        RetroFormatsSettings settings,
        IMediaPoolService mediaPoolService,
        IAudioPlayService audioPlayService,
        IEnumerable<ICollectionContextAction> collectionActions,
        IWorkflowEngine workflowEngine,
        IFolderContentRemover folderContentRemover,
        IDispatcher dispatcher)
        : base(mediaPoolService, messageBus, dispatcher)
    {
        _workflowEngine = workflowEngine;
        _folderContentRemover = folderContentRemover;
        _messageBus = messageBus;
        _collectionLoader = collectionLoader;
        _audioPlayService = audioPlayService;
        _settings = settings;
        _trackListViewModel = trackListViewModel;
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
        _messageBus.Subscribe<RetroCollectionRemovedEvent>(OnCollectionRemoved);
        _messageBus.Subscribe<ScopedLoudnessAnalysisCompletedEvent>(OnLoudnessAnalysisCompleted);
        _messageBus.Subscribe<RetroCollectionDeleteFailedEvent>(OnCollectionDeleteFailed);

        // Every refresh path (post-scan reload, settings change) routes back through a single
        // request → stream → reset-then-append flow, so there is one load path, not several.
        _messageBus.Subscribe<RetroLibraryLoadedEvent>(_ => RequestCollections());

        _messageBus.SubscribeAsync<RetroSettingsChangedEvent>(OnSettingsChangedAsync);

        // Empty-state shortcut: jump to the unified Scan tab and start scanning every media pool in
        // one click.
        StartScanCommand = ReactiveCommand.Create(GoToScannerAndScan);

        // The clear-filters button is enabled only while a chip is selected.
        ClearFilterCommand = ReactiveCommand.Create(ClearFilter, this.WhenAnyValue(x => x.IsFilterActive));
    }

    // Exposed as IList for the grid's ItemsSource binding; the concrete virtualizing collection is
    // held in _collections for the typed mutator calls.
    public IList Collections => _collections;

    public override IPluginDetailsViewModel DetailsViewModel => _trackListViewModel;

    // Driven by the master set, not the filtered grid, so an active filter that matches nothing shows a blank
    // grid under the filter strip rather than the "no tracks — scan" empty state (there *are* tracks; none
    // match). Genuinely empty (nothing scanned) still shows the empty state.
    public bool HasCollections => _allSummaries.Count > 0;

    // The label counts what the grid actually shows — the filtered tiles — so it reads as the live match count.
    public int CollectionCount => _collections.Count;

    public string CollectionCountLabel => $"{CollectionCount} Collection{(CollectionCount == 1 ? string.Empty : "s")}";

    // The toggleable badge chips above the grid, split by facet so the bar reads formats on the left and
    // machines on the right. One chip per distinct format / machine present across the whole library, rebuilt
    // as summaries stream in (selection preserved); toggling one re-narrows the grid in place without a reload.
    // The chip collections and their rebuild plumbing are the shared BadgeFacetGroups; this VM only supplies the
    // narrowing policy (co-refinement + pinning below).
    public BadgeFacetGroups Facets { get; } = new();

    // Collapses the filter bar when there is nothing to narrow by (e.g. a single-format, single-machine set).
    public bool HasBadgeFacets
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ReactiveCommand<Unit, Unit> StartScanCommand { get; }

    // Clears the facet selection; bound to the filter bar's trailing clear button.
    public ReactiveCommand<Unit, Unit> ClearFilterCommand { get; }

    // True when any facet chip is selected — gates the clear button's enabled state.
    public bool IsFilterActive
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public override IconDescriptor Icon => PackIconPhosphorIconsKind.Cpu;
    public override string FriendlyName => "Retro Collections";
    public override string PluginName => "Retro";

    // Declares that this tab owns retro collections, so the host can route one here from anywhere — e.g. a
    // global-search result clicked while another tab is selected — instead of falling back to the current
    // tab. The open path hydrates a RetroTrackCollection (see RetroCollectionLoader).
    public override bool OwnsCollection(TrackCollection collection)
        => collection is RetroTrackCollection;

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

    // Pool presence can change while the tab is hidden, so it re-reads on each activation.
    protected override Task InitialiseAsync()
        => RefreshHasMediaPoolAsync();

    // The library is requested once; later freshness arrives through the collection/loaded event
    // subscriptions above. Re-requesting on every switch re-streamed the whole set, resetting the grid and
    // rebuilding the facet strip — the visible badge-bar flicker.
    protected override Task InitialiseOnceAsync()
    {
        RequestCollections();
        return Task.CompletedTask;
    }

    private void RequestCollections()
    {
        _messageBus.PublishLatest(new MediaLibraryRequestItemsEvent(MediaLibraryIds.RetroMediaLibraryId), MediaLibraryIds.RetroMediaLibraryId);
    }

    private RetroCollectionViewModel CreateCollectionViewModel(RetroCollectionSummary summary)
    {
        var vm = new RetroCollectionViewModel(
            summary, _collectionActions, _collectionLoader.LoadAsync, MediaPoolService, _messageBus,
            _workflowEngine, _folderContentRemover, useMachineArtwork: _settings.UseMachineArtwork);
        // Fire-and-forget: OpenCollectionAsync owns its own error handling.
        vm.SelectCommand.Subscribe(unit => { _ = OpenCollectionAsync(vm); });
        return vm;
    }

    private void OnCollectionsAdded(RetroCollectionsAddedEvent e)
    {
        OnUi(() =>
        {
            // First batch resets both the master set and the grid (dropping any stale tiles); later batches
            // append in order. The grid receives only what the current filter admits, so streaming stays
            // incremental even under an active filter. No view models are created here — the collection
            // materializes them lazily as the grid realizes visible tiles.
            if (e.IsInitialBatch)
            {
                _allSummaries.Clear();
                _allSummaries.AddRange(e.Collections);
                RebuildFacets();
                _collections.ResetTo(Filtered(e.Collections));
                this.RaisePropertyChanged(nameof(HasCollections));
                // The initial batch is the first load settling (always published, even when empty) — drop
                // the loading gate so the empty-state page can show the scan prompt if there really is
                // nothing to list.
                IsLibraryLoading = false;
            }
            else
            {
                _allSummaries.AddRange(e.Collections);
                RebuildFacets();
                _collections.AppendRange(Filtered(e.Collections));
                this.RaisePropertyChanged(nameof(HasCollections));
            }
        });
    }

    // A collection was deleted: drop its tile and its master-set entry, then rebuild the facet strip (a whole
    // format/machine may have left the library with it) and re-raise HasCollections so an emptied library falls
    // back to the scan prompt. Mirrors AlbumsPluginViewModel.AlbumRemoved.
    private void OnCollectionRemoved(RetroCollectionRemovedEvent e)
    {
        OnUi(() =>
        {
            _collections.Remove(e.Id);
            _allSummaries.RemoveAll(s => s.Id == e.Id);
            RebuildFacets();
            this.RaisePropertyChanged(nameof(HasCollections));
        });
    }

    // Flash the grid tile when a per-collection loudness analysis finishes — the acknowledgement for an action
    // whose result is otherwise a badge the user may not be looking at, mirroring the album tab. The event is
    // the engine's generic one, so recognise our own source and read the collection id back out of the opaque
    // scope key this plugin itself put there. Only a materialized tile can flash.
    private void OnLoudnessAnalysisCompleted(ScopedLoudnessAnalysisCompletedEvent e)
    {
        if (e.SourceId != RetroTrack.Source || !RetroCollectionId.TryParse(e.ScopeKey, out var collectionId))
        {
            return;
        }

        OnUi(() => _collections.TryGetCachedViewModel(collectionId)?.FlashArtwork());
    }

    private void OnCollectionDeleteFailed(RetroCollectionDeleteFailedEvent e)
    {
        OnUi(() => OperationInfo = e.Message);
    }

    // Rebuilds both facet groups by co-refinement over the library's collections (each mapped to its
    // machines+formats): the format group shows what the machine selection allows and vice versa, selected
    // chips pinned. The shared BadgeFacetGroups owns the whole policy — this VM only supplies the items.
    private void RebuildFacets()
        => HasBadgeFacets = Facets.RefineFrom(SummaryBadges(), OnFilterChanged);

    // Each collection as its badge set (machines + formats), the items the facet co-refinement narrows over.
    private IReadOnlyList<IReadOnlyList<MediaBadge>> SummaryBadges()
        => _allSummaries
            .Select(summary => (IReadOnlyList<MediaBadge>)RetroCollectionBadges.For(summary).ToList())
            .ToList();

    // A chip was toggled: re-derive both strips against the new selection (each narrowed by the other), then
    // re-narrow the grid through the combined selection. A one-off rebuild on a user action, so ResetTo is fine.
    // Also broadcast the selection so an open track list narrows its subsongs to match the visible tiles.
    private void OnFilterChanged()
    {
        RebuildFacets();
        var selected = Facets.Selected.ToImmutableArray();
        _collections.ResetTo(Filtered(_allSummaries));
        IsFilterActive = !selected.IsEmpty;
        _messageBus.Publish(new RetroCollectionFilterChangedEvent(selected));
    }

    // Clears every selected chip, then runs the standard filter-changed path: re-refine the strips (lifting the
    // dimming), re-narrow the grid and re-broadcast the now-empty selection to the open track list.
    private void ClearFilter()
    {
        Facets.ClearSelection();
        OnFilterChanged();
    }

    // The summaries the current chip selection admits. Empty selection returns the source untouched (no
    // allocation on the streaming fast path); otherwise a collection is kept when its badges satisfy the
    // filter — OR within a facet, AND across facets, the same BadgeFilter the search bar uses.
    private IReadOnlyList<RetroCollectionSummary> Filtered(IReadOnlyList<RetroCollectionSummary> source)
    {
        var filter = CurrentFilter();
        return filter.IsEmpty
            ? source
            : source.Where(summary => filter.Matches(RetroCollectionBadges.For(summary))).ToList();
    }

    private BadgeFilter CurrentFilter()
    {
        var selected = Facets.Selected.ToImmutableArray();
        return selected.IsEmpty
            ? BadgeFilter.Empty
            : new BadgeFilter
            {
                Selected = selected
            };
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
            OnUi(() => OperationInfo = $"The collection could not be opened. {FriendlyError.Describe(ex)}");
            Log.Logger.Error(ex, "Opening retro collection {Collection} failed", vm.Id);
        }
    }

    // Async so the bus serialises it on this VM's lane and the refresh runs inline: two rapid settings
    // changes then complete their refresh in order rather than racing two concurrent reloads. Unlike the
    // UI-collection handlers, this work isn't confined to the dispatcher (it touches audio-domain state
    // and publishes a collection-refresh), so the serial lane is what keeps it ordered.
    private async Task OnSettingsChangedAsync(RetroSettingsChangedEvent e)
    {
        _settings.MinSubsongDurationSeconds = e.MinSubsongDurationSeconds;
        // Toggling machine artwork takes effect on the reload below: the grid rebuilds its tiles, and each
        // new RetroCollectionViewModel reads the updated flag.
        _settings.UseMachineArtwork = e.UseMachineArtwork;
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