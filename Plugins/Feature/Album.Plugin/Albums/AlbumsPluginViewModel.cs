// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections;
using System.Reactive;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using Album.Plugin.Artwork;
using Album.Plugin.Events;
using Album.Plugin.Search;
using Album.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.Extensions;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.UI;
using Aurena.UI.Common;
using Aurena.UI.Icons;
using Aurena.Workflow.Abstractions;
using Avalonia.Threading;
using IconPacks.Avalonia.PhosphorIcons;
using Microsoft.Extensions.Configuration;
using ReactiveUI;
using ReactiveUI.Avalonia;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Albums;

internal class AlbumsPluginViewModel : MediaPluginViewModel
{
    // The unified Scan tab's PluginName, used to navigate there from the empty-state scan prompt.
    private const string ScanPluginName = "Scan";

    private readonly VirtualizingItemsSource<Models.AlbumSnapshot, AlbumGridItemViewModel, AlbumId> _albums;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly SearchResultsViewModel _searchResultsViewModel;
    private readonly SortOption[] _sortOptions;
    private readonly Subject<Unit> _sortTrigger = new();
    private readonly TrackListViewModel _trackListViewModel;
    private readonly IWorkflowEngine _workflowEngine;
    private WorkflowId? _artworkWorkflowId;
    private Action _currentSort;
    private string _currentSortMode;
    private bool _initialized;

    public AlbumsPluginViewModel(
        IMemoryMessageBus messageBus,
        IMediaPoolService mediaPoolService,
        IWorkflowEngine workflowEngine,
        Func<Models.AlbumSnapshot, AlbumGridItemViewModel> albumGridItemFactory,
        TrackListViewModel trackListViewModel,
        IDispatcher dispatcher,
        IConfiguration configuration,
        IEnumerable<ILibraryScanAction> libraryScanActions,
        SearchResultsViewModel searchResultsViewModel)
        : base(dispatcher, messageBus)
    {
        _searchResultsViewModel = searchResultsViewModel;
        _messageBus = messageBus;
        _mediaPoolService = mediaPoolService;
        _workflowEngine = workflowEngine;
        _albums = new VirtualizingItemsSource<Models.AlbumSnapshot, AlbumGridItemViewModel, AlbumId>(
            albumGridItemFactory, a => a.Id, (vm, album) => vm.Album = album);
        _trackListViewModel = trackListViewModel;
        ScanActions = libraryScanActions.Select(a => new LibraryScanActionViewModel(a)).ToList();
        // Empty-state shortcut: jump to the unified Scan tab and start scanning every media pool in
        // one click.
        StartScanCommand = ReactiveCommand.Create(GoToScannerAndScan);
        OpenMediaPoolsCommand = ReactiveCommand.Create(() =>
            _messageBus.Publish(new OpenEditorRequestedEvent("MediaPools")));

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

        // A completed library scan that added or changed albums kicks off an artwork sweep — now a
        // workflow the engine owns, submitted on this subscriber's own lane rather than a detached Task.Run.
        _messageBus.SubscribeAsync<MediaLibraryScanCompletedEvent>(OnLibraryScanCompletedAsync);
        _messageBus.SubscribeAsync<MediaPoolsChangedEvent>(_ => RefreshHasMediaPoolAsync());

        // The Album tab only *observes* the artwork workflow: this projection of the engine's status
        // stream drives the progress + cancel affordance and holds no execution state of its own.
        SubscribeOnUi<WorkflowStatusChangedEvent>(e => OnArtworkWorkflowStatus(e.Status));

        ScanArtworkCommand = ReactiveCommand.CreateFromTask(SubmitArtworkScanAsync,
            this.WhenAnyValue(x => x.ArtworkScanActive, active => !active));
        CancelArtworkScanCommand = ReactiveCommand.CreateFromTask(CancelArtworkScanAsync,
            this.WhenAnyValue(x => x.ArtworkScanActive));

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

    public bool ShowAlbumCount => AlbumCount > 0;

    public bool HasAlbums => AlbumCount > 0;

    // Drives the empty page: without a media pool the tab points the user at the Media Pools
    // editor instead of inviting a (futile) scan.
    public bool HasMediaPool
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ReactiveCommand<Unit, Unit> StartScanCommand { get; }
    public ReactiveCommand<Unit, Unit> OpenMediaPoolsCommand { get; }

    public IReadOnlyList<LibraryScanActionViewModel> ScanActions { get; }

    // The artwork sweep runs as a workflow the engine owns; these three are a read-only projection of its
    // status stream, written only on the UI lane (in OnArtworkWorkflowStatus). The tab shows progress and
    // offers a cancel without holding any execution state of its own — the inverse of the owned
    // CancellationTokenSource this replaced.
    public bool ArtworkScanActive
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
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

    public ReactiveCommand<Unit, Unit> ScanArtworkCommand { get; }
    public ReactiveCommand<Unit, Unit> CancelArtworkScanCommand { get; }

    public override IconDescriptor Icon => PackIconPhosphorIconsKind.VinylRecord;

    public override string FriendlyName => "Albums";

    public override string PluginName => "Albums";

    public override IPluginDetailsViewModel DetailsViewModel => _trackListViewModel;

    public override bool SupportsSearch => true;

    public override ISearchResultsViewModel SearchResultsViewModel => _searchResultsViewModel;

    public override IReadOnlyList<SortOption> SortOptions => _sortOptions;

    // Exposed as IList for the grid's ItemsSource binding; the concrete virtualizing collection is
    // held in _albums for the typed mutator calls.
    public IList Albums => _albums;

    public int AlbumCount => _albums.Count;

    public string AlbumCountLabel => $"{AlbumCount} Album{(AlbumCount == 1 ? string.Empty : "s")}";

    public override bool OwnsCollection(TrackCollection collection)
        => collection is Models.Album;

    protected override async Task InitialiseAsync()
    {
        await RefreshHasMediaPoolAsync();
        await AdoptInFlightArtworkScanAsync();

        if (_initialized)
        {
            return;
        }

        _initialized = true;
        _messageBus.Publish(new MediaLibraryRequestItemsEvent(MediaLibraryIds.AlbumMediaLibraryId));
    }

    private async Task RefreshHasMediaPoolAsync()
    {
        var pools = await _mediaPoolService.GetAllAsync();
        await RunOnUi(() => HasMediaPool = pools.Count > 0);
    }

    public override void PerformSearch(string searchterms)
    {
        // The grid (MediaPanels) is hidden behind the search-results overlay while a search is active,
        // and search matches surface separately via AlbumSearchResultsEvent — so the grid must keep its
        // full contents, not be emptied here. Emptying it left the grid blank when navigation returned
        // to MediaPanels before the async empty-search refill ran (e.g. the transport "back to album"
        // button clears the search text, and a back-press inside that throttle window lands on an empty
        // grid showing the "No albums found" empty state despite a populated library).
        _messageBus.Publish(new MediaLibrarySearchItemsEvent(MediaLibraryIds.AlbumMediaLibraryId, searchterms));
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

    private async Task OnLibraryScanCompletedAsync(MediaLibraryScanCompletedEvent e)
    {
        // Only sweep for artwork when the album scan actually added or changed albums — a clean
        // re-scan (nothing found) has no new albums to fetch art for.
        if (e.Id == MediaLibraryIds.AlbumMediaLibraryId && e.ItemsChanged > 0)
        {
            await SubmitArtworkScanAsync();
        }
    }

    // Hand the library-wide artwork sweep to the workflow engine. The exclusive key serialises it against
    // any other artwork sweep, so two never run at once (the F1 hazard); a redundant submission is a fast
    // no-op because the node skips every album that already has artwork. Attributed to this tab (§18) so the
    // projection below can recognise it as ours in a stream that reports everyone's — including on the next
    // launch, when the id this call returns is long gone.
    private async Task SubmitArtworkScanAsync() =>
        await _workflowEngine.SubmitAsync(new WorkflowDefinition(
            "Album artwork",
            [new WorkflowNodeDefinition(ArtworkScanNode.LogicalName, new ArtworkScanNodeParameters())],
            new WorkflowResourceKey(ArtworkScanNode.LogicalName),
            PluginName));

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
                _artworkWorkflowId = null;
                ArtworkScanActive = false;
                ArtworkProgress = 0;
                ArtworkStatusMessage = string.Empty;
            }

            return;
        }

        // 1. Is it ours? Origin, not the id we happen to be holding — that is what survives a restart (§18).
        // 2. Is the artwork node the one *running*? Asking whether the workflow merely contains that node
        //    would have this tab adopt the library scan, whose chain ends with it (§12.4).
        if (status.Origin != PluginName || CurrentNodeOf(status) != ArtworkScanNode.LogicalName)
        {
            return;
        }

        _artworkWorkflowId = status.Id;
        ArtworkScanActive = true;
        ArtworkProgress = status.CurrentNodeFraction;
        ArtworkStatusMessage = status.Message ?? "Fetching artwork…";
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