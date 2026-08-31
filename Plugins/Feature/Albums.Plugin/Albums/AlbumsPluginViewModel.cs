// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections;
using System.Reactive;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using Albums.Plugin.Artwork;
using Albums.Plugin.Events;
using Albums.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.Extensions;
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
using Microsoft.Extensions.Configuration;
using ReactiveUI;
using ReactiveUI.Avalonia;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Albums;

internal class AlbumsPluginViewModel : MediaLibraryPluginViewModel
{
    // The unified Scan tab's PluginName, used to navigate there from the empty-state scan prompt.
    private const string ScanPluginName = "Scan";

    private readonly VirtualizingItemsSource<Models.AlbumSnapshot, AlbumGridItemViewModel, AlbumId> _albums;
    private readonly IMemoryMessageBus _messageBus;
    private readonly SortOption[] _sortOptions;
    private readonly Subject<Unit> _sortTrigger = new();
    private readonly TrackListViewModel _trackListViewModel;
    private readonly IWorkflowEngine _workflowEngine;
    private WorkflowId? _artworkWorkflowId;
    private Action _currentSort;
    private string _currentSortMode;

    public AlbumsPluginViewModel(
        IMemoryMessageBus messageBus,
        IMediaPoolService mediaPoolService,
        IWorkflowEngine workflowEngine,
        Func<Models.AlbumSnapshot, AlbumGridItemViewModel> albumGridItemFactory,
        TrackListViewModel trackListViewModel,
        IDispatcher dispatcher,
        IConfiguration configuration,
        IEnumerable<ILibraryScanAction> libraryScanActions)
        : base(mediaPoolService, messageBus, dispatcher)
    {
        _messageBus = messageBus;
        _workflowEngine = workflowEngine;
        _albums = new VirtualizingItemsSource<Models.AlbumSnapshot, AlbumGridItemViewModel, AlbumId>(
            albumGridItemFactory, a => a.Id, (vm, album) => vm.Album = album);
        _trackListViewModel = trackListViewModel;
        ScanActions = libraryScanActions.Select(a => new LibraryScanActionViewModel(a)).ToList();
        // Empty-state shortcut: jump to the unified Scan tab and start scanning every media pool in
        // one click.
        StartScanCommand = ReactiveCommand.Create(GoToScannerAndScan);

        var artist = new SortOption
        {
            Label = "Artist",
            Tooltip = "Order albums alphabetically by artist name",
            IconKind = PackIconPhosphorIconsKind.UserSound,
            SelectCommand = null!
        };
        var album = new SortOption
        {
            Label = "Album",
            Tooltip = "Order albums alphabetically by album title",
            IconKind = PackIconPhosphorIconsKind.VinylRecord,
            SelectCommand = null!
        };
        var year = new SortOption
        {
            Label = "Year",
            Tooltip = "Order albums by release year",
            IconKind = PackIconPhosphorIconsKind.Calendar,
            SelectCommand = null!
        };
        var dateAdded = new SortOption
        {
            Label = "Date Added",
            Tooltip = "Order albums by when they were added to the library",
            IconKind = PackIconPhosphorIconsKind.CalendarPlus,
            SelectCommand = null!
        };
        _sortOptions = [artist, album, year, dateAdded];

        var savedSortMode = configuration["Album.Plugin:SortMode"] ?? "Album";
        var savedSortDescending = bool.TryParse(configuration["Album.Plugin:SortDescending"], out var desc) && desc;
        SortDescending = savedSortDescending;

        var (initial, initialSort) = savedSortMode switch
        {
            "Artist" => (artist, (Action)SortByArtist),
            "Year" => (year, SortByYear),
            "DateAdded" => (dateAdded, SortByDateAdded),
            _ => (album, SortByAlbum)
        };
        initial.IsActive = true;
        _currentSort = initialSort;
        _currentSortMode = savedSortMode switch
        {
            "Artist" or "Year" or "DateAdded" => savedSortMode,
            _ => "Album"
        };

        void Select(SortOption selected, Action sort, string mode)
        {
            foreach (var o in _sortOptions)
            {
                o.IsActive = false;
            }

            selected.IsActive = true;
            _currentSort = sort;
            _currentSortMode = mode;
            sort();
            _messageBus.Publish(new AlbumSortChangedEvent(_currentSortMode, SortDescending));
        }

        artist.SelectCommand = ReactiveCommand.Create(() => Select(artist, SortByArtist, "Artist"));
        album.SelectCommand = ReactiveCommand.Create(() => Select(album, SortByAlbum, "Album"));
        year.SelectCommand = ReactiveCommand.Create(() => Select(year, SortByYear, "Year"));
        dateAdded.SelectCommand = ReactiveCommand.Create(() => Select(dateAdded, SortByDateAdded, "DateAdded"));
        _messageBus.Subscribe<AlbumsAddedEvent>(AlbumsAdded);
        _messageBus.Subscribe<AlbumAddedEvent>(AlbumAdded);
        _messageBus.Subscribe<AlbumUpdatedEvent>(AlbumUpdated);
        _messageBus.Subscribe<AlbumRemovedEvent>(AlbumRemoved);
        _messageBus.Subscribe<AlbumDeleteFailedEvent>(OnAlbumDeleteFailed);
        _messageBus.Subscribe<AlbumRescanCompletedEvent>(OnAlbumRescanCompleted);
        _messageBus.Subscribe<ScopedLoudnessAnalysisCompletedEvent>(OnLoudnessAnalysisCompleted);

        // The post-scan artwork sweep is no longer triggered here off MediaLibraryScanCompletedEvent: it is a
        // node chained onto the end of the scan workflow the Scan tab submits (§12.4), so a scan fetches its
        // own artwork. This tab keeps only the manual "Fetch artwork" affordance below.
        // The Album tab only *observes* the artwork workflow: this projection of the engine's status
        // stream drives the progress + cancel affordance and holds no execution state of its own.
        SubscribeOnUi<WorkflowStatusChangedEvent>(e => OnArtworkWorkflowStatus(e.Status));

        ScanArtworkCommand = ReactiveCommand.CreateFromTask(SubmitArtworkScanAsync,
            this.WhenAnyValue(x => x.ArtworkScanActive, active => !active));
        CancelArtworkScanCommand = ReactiveCommand.CreateFromTask(CancelArtworkScanAsync,
            this.WhenAnyValue(x => x.ArtworkScanCancellable));

        _albums.CollectionChanged += (_, _) =>
        {
            this.RaisePropertyChanged(nameof(AlbumCount));
            this.RaisePropertyChanged(nameof(AlbumCountLabel));
            this.RaisePropertyChanged(nameof(ShowAlbumCount));
            this.RaisePropertyChanged(nameof(HasAlbums));
        };

        _sortTrigger
            .Throttle(TimeSpan.FromMilliseconds(150))
            .ObserveOn(AvaloniaScheduler.Instance)
            .Subscribe(_ => _currentSort());
    }

    public Interaction<string, Unit> ShowErrorInteraction { get; } = new();

    // The count yields the footer's centre to the artwork-retrieval readout while a sweep runs, and cross-fades
    // back once it ends (ArtworkScanActive's setter re-raises this). Only shown when there is a count to give.
    public bool ShowAlbumCount => AlbumCount > 0 && !ArtworkScanActive;

    public bool HasAlbums => AlbumCount > 0;

    public ReactiveCommand<Unit, Unit> StartScanCommand { get; }

    public IReadOnlyList<LibraryScanActionViewModel> ScanActions { get; }

    // The artwork sweep runs as a workflow the engine owns; these three are a read-only projection of its
    // status stream, written only on the UI lane (in OnArtworkWorkflowStatus). The tab shows progress and
    // offers a cancel without holding any execution state of its own — the inverse of the owned
    // CancellationTokenSource this replaced.
    public bool ArtworkScanActive
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);

            // The centre of the footer cross-fades between the album count and the artwork readout, so the
            // count's visibility turns on this too — re-raise it whenever the sweep starts or stops.
            this.RaisePropertyChanged(nameof(ShowAlbumCount));
        }
    }

    public double ArtworkProgress
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string ArtworkStatusMessage
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    // Progress lights whenever the artwork node is running, in any workflow (a standalone sweep or a library
    // scan that has reached its artwork stage — §12.4). Cancel, though, is offered only for the tab's own
    // standalone sweep: cancelling a node cancels its whole workflow, so a Cancel on a library scan's artwork
    // stage would silently abort the entire scan. Shape (an artwork-only workflow), not origin, decides — a
    // sweep recovered after a restart has no in-memory owner but is still safe to cancel (§12.4/§18.3).
    public bool ArtworkScanCancellable
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ReactiveCommand<Unit, Unit> ScanArtworkCommand { get; }
    public ReactiveCommand<Unit, Unit> CancelArtworkScanCommand { get; }

    public override IconDescriptor Icon => PackIconPhosphorIconsKind.VinylRecord;

    public override string FriendlyName => "Albums";

    public override string PluginName => "Albums";

    public override IPluginDetailsViewModel DetailsViewModel => _trackListViewModel;

    public override IReadOnlyList<SortOption> SortOptions => _sortOptions;

    // Exposed as IList for the grid's ItemsSource binding; the concrete virtualizing collection is
    // held in _albums for the typed mutator calls.
    public IList Albums => _albums;

    public int AlbumCount => _albums.Count;

    public string AlbumCountLabel => $"{AlbumCount} Album{(AlbumCount == 1 ? string.Empty : "s")}";

    public override bool OwnsCollection(TrackCollection collection)
        => collection is Models.Album;

    // Pool presence and any in-flight artwork scan can both change while the tab is hidden, so these
    // re-evaluate on each activation.
    protected override async Task InitialiseAsync()
    {
        await RefreshHasMediaPoolAsync();
        await AdoptInFlightArtworkScanAsync();
    }

    // The library is requested once; streamed batches and the album add/remove subscriptions keep it fresh
    // thereafter.
    protected override Task InitialiseOnceAsync()
    {
        _messageBus.PublishLatest(new MediaLibraryRequestItemsEvent(MediaLibraryIds.AlbumMediaLibraryId), MediaLibraryIds.AlbumMediaLibraryId);
        return Task.CompletedTask;
    }

    private void AlbumsAdded(AlbumsAddedEvent e)
    {
        OnUi(() =>
        {
            // A fresh full load starts here (ResetTo drops any partial state from an overlapping
            // earlier load); subsequent streamed batches append in order. No VMs are created here —
            // the collection materializes them lazily as the grid realizes visible items.
            if (e.IsInitialBatch)
            {
                _albums.ResetTo(e.Albums);
                // The initial batch is the first load settling (even when empty) — drop the loading gate
                // so the empty-state page can now show the right prompt if the library really is empty.
                IsLibraryLoading = false;
            }
            else
            {
                _albums.AppendRange(e.Albums);
            }

            if (!e.PreSorted)
            {
                _sortTrigger.OnNext(Unit.Default);
            }
        });
    }

    private void AlbumAdded(AlbumAddedEvent e)
    {
        OnUi(() =>
        {
            _albums.Upsert(e.Album);
            _sortTrigger.OnNext(Unit.Default);
        });
    }

    private void AlbumUpdated(AlbumUpdatedEvent e)
    {
        OnUi(() =>
        {
            // Upsert updates the model and any cached VM in place (VM.Album setter raises the bound
            // property changes); a brand-new album is appended and needs a re-sort.
            if (_albums.Upsert(e.Album))
            {
                _sortTrigger.OnNext(Unit.Default);
                return;
            }

            // Refresh artwork only if the VM is currently materialized; an unrealized album picks up
            // the new artwork when it is next realized from the updated model. The open track list
            // refreshes itself — TrackListViewModel.OnAlbumUpdated handles the selected album.
            var cached = _albums.TryGetCachedViewModel(e.Album.Id);
            if (cached?.ArtworkPath is not null)
            {
                cached.ArtworkUpdated();
            }
        });
    }

    private void AlbumRemoved(AlbumRemovedEvent e)
    {
        OnUi(() => _albums.Remove(e.Id));
    }

    // Flash the grid tile to acknowledge a completed rescan. Only a materialized tile can flash (an
    // off-screen album has no VM to bump and nothing on screen to pulse); the open detail header flashes
    // itself via TrackListViewModel's own subscription.
    private void OnAlbumRescanCompleted(AlbumRescanCompletedEvent e)
    {
        OnUi(() => _albums.TryGetCachedViewModel(e.Id)?.FlashArtwork());
    }

    // Flash the grid tile when a per-album loudness analysis finishes — the same acknowledgement a completed
    // rescan gives, for an action whose result is otherwise a badge the user may not be looking at. The event
    // is the engine's generic one, so recognise our own source and read the album id back out of the opaque
    // scope key this plugin itself put there.
    private void OnLoudnessAnalysisCompleted(ScopedLoudnessAnalysisCompletedEvent e)
    {
        if (e.SourceId != AlbumFacetMapper.Source || !AlbumId.TryParse(e.ScopeKey, out var albumId))
        {
            return;
        }

        OnUi(() => _albums.TryGetCachedViewModel(albumId)?.FlashArtwork());
    }

    private void OnAlbumDeleteFailed(AlbumDeleteFailedEvent e)
    {
        OnUi(() => ShowErrorInteraction.Handle(e.Message).Subscribe());
    }

    protected override void OnSortDirectionChanged()
    {
        _currentSort();
        _messageBus.Publish(new AlbumSortChangedEvent(_currentSortMode, SortDescending));
    }

    // Sorting orders the Album models (not the VMs) and reorders the virtualized collection, so a
    // full sort never materializes a view model for an off-screen album.
    private void SortByAlbum()
    {
        var sorted = _albums.Items
            .OrderByDirection(SortDescending, a => a.SortName, StringComparer.Ordinal)
            .ThenBy(a => a.Year)
            .ToList();

        _albums.Reorder(sorted);
    }

    private void SortByArtist()
    {
        var sorted = _albums.Items
            .OrderByDirection(SortDescending, a => a.ArtistSortName, StringComparer.Ordinal)
            .ThenBy(a => a.Year)
            .ThenBy(a => a.SortName)
            .ToList();

        _albums.Reorder(sorted);
    }

    private void SortByDateAdded()
    {
        var sorted = _albums.Items.OrderByDirection(SortDescending, a => a.DateAdded).ToList();
        _albums.Reorder(sorted);
    }

    private void SortByYear()
    {
        var sorted = _albums.Items.OrderByDirection(SortDescending, a => a.Year).ToList();
        _albums.Reorder(sorted);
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

    // Hand the library-wide artwork sweep to the workflow engine. The exclusive key serialises it against
    // any other artwork sweep, so two never run at once (the F1 hazard); a redundant submission is a fast
    // no-op because the node skips every album that already has artwork. Attributed to this tab (§18) so the
    // projection below can recognise it as ours in a stream that reports everyone's — including on the next
    // launch, when the id this call returns is long gone.
    // The manual "Fetch artwork" sweep: the same artwork node the post-scan contributor builds, over the whole
    // library (empty pool set) — there's no telling which pools hold albums, so a full sweep is the point.
    // Submitted exactly as a Scan-tab artwork run would be: exclusive on the shared media-library scan lane (so it
    // can't run alongside a scan or a second sweep and double-fetch), and stamped with the scan origin so the Scan
    // tab tracks it (its status message + per-pool breathing) just like its own scans. This tab still shows the
    // sweep too — its projection recognises the running artwork node by shape, not origin.
    private async Task SubmitArtworkScanAsync() =>
        await _workflowEngine.SubmitAsync(new WorkflowDefinition(
            "Scan library",
            [ArtworkScanNode.Definition()],
            new WorkflowResourceKey(WorkflowResourceKeys.MediaLibraryScan),
            WorkflowOrigins.MediaLibraryScan));

    private async Task CancelArtworkScanAsync()
    {
        if (_artworkWorkflowId is { } id)
        {
            await _workflowEngine.CancelAsync(id);
        }
    }

    // Read-only projection of the engine's status stream onto the tab's artwork affordance. Runs on the UI
    // lane (SubscribeOnUi), so every write to the projection state is single-threaded. The stream carries
    // every workflow in the app, so this answers two separate questions about each one — see below.
    private void OnArtworkWorkflowStatus(WorkflowStatusSnapshot status)
    {
        // Terminal first, and judged only on the id: a finished workflow reports an index past its last node,
        // so the "is the artwork node running" test below cannot recognise it. Clearing only the sweep we are
        // tracking is what lets a later queued sweep that has already announced itself keep the affordance lit
        // through the hand-off.
        if (status.Status is WorkflowStatus.Completed or WorkflowStatus.Cancelled or WorkflowStatus.Faulted)
        {
            if (status.Id == _artworkWorkflowId)
            {
                ClearArtworkAffordance();
            }

            return;
        }

        // Light whenever the artwork node is the one *running* — the standalone sweep or a library scan that has
        // reached its artwork stage (§12.4). Not gated on origin: a scan's artwork progress is still artwork
        // progress this tab should show. Asking whether the workflow merely *contains* the node would instead
        // light the affordance from the first scan pool onwards.
        if (CurrentNodeOf(status) != ArtworkScanNode.LogicalName)
        {
            // The sweep we are tracking has moved on to a later node — a library scan going from its artwork
            // stage to loudness analysis. The sweep is over even though its workflow is not, so the terminal
            // branch above will not fire for the rest of that (long) run: clear here, or the footer keeps
            // showing the last album illustrated until the whole scan ends. Guarded on the tracked id for the
            // same reason the terminal branch is — the stream carries every workflow in the app.
            if (status.Id == _artworkWorkflowId)
            {
                ClearArtworkAffordance();
            }

            return;
        }

        _artworkWorkflowId = status.Id;
        ArtworkScanActive = true;

        // Cancel only the tab's own standalone sweep — an artwork-only workflow. Cancelling a node cancels its
        // whole workflow, so a Cancel on a library scan's artwork stage would abort the entire scan; the
        // Workflows tab already offers that on its row.
        ArtworkScanCancellable = status.NodeNames.Length == 1;

        ArtworkProgress = status.CurrentNodeFraction;
        ArtworkStatusMessage = status.Message ?? "Fetching artwork…";
    }

    private void ClearArtworkAffordance()
    {
        _artworkWorkflowId = null;
        ArtworkScanActive = false;
        ArtworkScanCancellable = false;
        ArtworkProgress = 0;
        ArtworkStatusMessage = string.Empty;
    }

    private static string? CurrentNodeOf(WorkflowStatusSnapshot status) =>
        status.CurrentNodeIndex >= 0 && status.CurrentNodeIndex < status.NodeNames.Length
            ? status.NodeNames[status.CurrentNodeIndex]
            : null;

    // Adopt a sweep that is already in flight. Launch recovery re-emits a recovered workflow's status while
    // the host is still starting hosted services — before this tab exists to hear it — so relying on the live
    // stream alone would leave a recovered sweep running invisibly here until its next progress tick (§18.4).
    // Narrow race accepted: a sweep that finishes between the query and this apply leaves the affordance lit
    // until the next sweep's terminal status clears it.
    private async Task AdoptInFlightArtworkScanAsync()
    {
        var active = await _workflowEngine.GetActiveAsync();
        await RunOnUi(() =>
        {
            foreach (var status in active)
            {
                OnArtworkWorkflowStatus(status);
            }
        });
    }
}