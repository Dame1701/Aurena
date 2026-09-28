// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Windows.Input;
using Albums.Plugin.Albums;
using Albums.Plugin.Events;
using Albums.Plugin.Metadata;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.Extensions;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Extensibility;
using Aurena.UI.Common;
using Aurena.UI.TrackList;
using Avalonia.Threading;
using DynamicData;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Tracks;

internal class TrackListViewModel : TrackDetailsViewModelBase, IAlbumEditorHost
{
    private readonly Func<Models.AlbumSnapshot, AlbumGridItemViewModel> _albumViewModelFactory;
    private readonly IBadgeRegistry _badgeRegistry;
    private readonly TrackContextActions _contextActions;
    private readonly IFavouriteService _favouriteService;
    private readonly ILogger<TrackListViewModel> _logger;
    private readonly ILoudnessService _loudnessService;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IRatingService _ratingService;
    private readonly TrackReorderController _reorder;
    private readonly ISidecarService _sidecarService;
    private readonly AlbumTrackStore _trackStore;
    private readonly CompositeDisposable _trackSubscriptions = new();
    private AlbumGridItemViewModel? _currentAlbumViewModel;

    // Items list for UI binding — may include DiscGroupHeaderViewModel entries when multi-disc.
    private List<object> _items = [];
    private int _selectedTrackIndex;

    public TrackListViewModel(
        IMemoryMessageBus messageBus,
        IAudioPlayService audioPlayService,
        IDispatcher dispatcher,
        TrackContextActions contextActions,
        Func<Models.AlbumSnapshot, AlbumGridItemViewModel> albumViewModelFactory,
        IMediaPoolService mediaPoolService,
        ISidecarService sidecarService,
        IRatingService ratingService,
        IFavouriteService favouriteService,
        ILoudnessService loudnessService,
        AlbumTrackStore trackStore,
        IBadgeRegistry badgeRegistry,
        Func<IAlbumEditorHost, AlbumMetadataEditorViewModel> editorFactory,
        ILogger<TrackListViewModel> logger)
        : base(messageBus, audioPlayService, dispatcher)
    {
        _contextActions = contextActions;
        _badgeRegistry = badgeRegistry;
        _ratingService = ratingService;
        _favouriteService = favouriteService;
        _loudnessService = loudnessService;
        _logger = logger;
        _albumViewModelFactory = albumViewModelFactory;
        _mediaPoolService = mediaPoolService;
        _sidecarService = sidecarService;
        _trackStore = trackStore;

        LoudnessStatus = new ScopedLoudnessStatusViewModel(messageBus, dispatcher);

        // The footer caption counts the rows, so it re-reads whenever they change (an album opening, a
        // rescan adding one). Rows are only ever mutated on the UI thread, so this raises there too.
        Tracks.CollectionChanged += (_, _) => this.RaisePropertyChanged(nameof(TrackCountLabel));

        Editor = editorFactory(this);
        _reorder = new TrackReorderController(Tracks, GetEffectiveDiscNumber);

        // Mirror the editor's active flag onto the list's view-facing edit-mode properties.
        Editor.WhenAnyValue(x => x.IsActive).Subscribe(_ =>
        {
            this.RaisePropertyChanged(nameof(IsEditMode));
            this.RaisePropertyChanged(nameof(IsNotEditMode));
            this.RaisePropertyChanged(nameof(ShowEditButton));
        });

        // Glow, and the shared rating/favourite/loudness row updates, are handled by the base; only the
        // header-artwork flash on a finished analysis is this list's own.
        //
        // SubscribeAsync, so the reload is awaited on this subscriber's serial lane. Started as
        // fire-and-forget it returned before the re-hydrate and the Tracks rebuild had run, letting two
        // reloads interleave and the slower one's rows land last under the newer album's header.
        MessageBus.SubscribeAsync<MediaBrowserTrackCollectionChangedEvent>(TrackCollectionChangedAsync);
        // SubscribeAsync: a track set that changed reloads the album from the store, and that await has to
        // stay on this subscriber's serial lane alongside the other reloads (AURBUS003).
        MessageBus.SubscribeAsync<AlbumUpdatedEvent>(OnAlbumUpdatedAsync);
        MessageBus.Subscribe<AlbumRescanCompletedEvent>(OnAlbumRescanCompleted);
        MessageBus.Subscribe<ScopedLoudnessAnalysisCompletedEvent>(OnLoudnessAnalysisCompleted);
        MessageBus.Subscribe<DeleteAlbumRequestEvent>(OnDeleteAlbumRequested);

        BackToMainViewCommand = ReactiveCommand.Create(BackToAlbums);
        ItemDoubleClickedCommand = ReactiveCommand.Create<int>(ItemDoubleClicked);
        // Reordering mutates track index/order, which a running fingerprint scan is about to overwrite,
        // so it's disabled while the edit session is locked, like the editor's other mutating commands.
        var notLocked = this.WhenAnyValue(x => x.Editor.EditSession.IsLocked, locked => !locked);
        RenumberCommand = ReactiveCommand.Create(RenumberTracks, notLocked);
        ResortTracksCommand = ReactiveCommand.Create(
            ResortTracks,
            this.WhenAnyValue(
                x => x.IsEditMode, x => x.Editor.EditSession.IsLocked, (edit, locked) => edit && !locked));
    }

    public AlbumMetadataEditorViewModel Editor { get; }

    public ICommand BackToMainViewCommand { get; }

    public ICommand ItemDoubleClickedCommand { get; }

    public ICommand RenumberCommand { get; }

    public ICommand ResortTracksCommand { get; }

    // Track index within the flat Tracks list (used for playback).
    public int SelectedTrackIndex
    {
        get => _selectedTrackIndex;
        set
        {
            if (_selectedTrackIndex == value)
            {
                return;
            }

            _selectedTrackIndex = value;
            this.RaisePropertyChanged();
            this.RaisePropertyChanged(nameof(SelectedItemIndex));
        }
    }

    // UI index in the Items list (includes disc-header rows).
    public int SelectedItemIndex
    {
        get => TrackItemsBuilder.TrackIndexToItemIndex(Items, _selectedTrackIndex);
        set
        {
            var trackIndex = TrackItemsBuilder.ItemIndexToTrackIndex(Items, value);
            if (trackIndex >= 0)
            {
                SelectedTrackIndex = trackIndex;
            }
        }
    }

    // Drives a fade-in of the track list: set to 0 when a new album opens (header shows instantly),
    // then to 1 once its tracks have hydrated, so the rows ease in (matching the artwork fade)
    // rather than popping. The view binds the list's Opacity to this with a 200ms transition.
    public double TracksOpacity
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = 1;

    public AlbumGridItemViewModel? CurrentAlbumViewModel
    {
        get => _currentAlbumViewModel;
        private set => this.RaiseAndSetIfChanged(ref _currentAlbumViewModel, value);
    }

    public string CollectionName
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string CollectionArtist
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public uint CollectionYear
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsEditMode => Editor.IsActive;

    public bool IsNotEditMode => !Editor.IsActive;

    // The one rule the drag-reorder drop handler asks: the list is being edited and no mutating
    // operation (a fingerprint scan) holds the lock — the same gate the reorder commands bind to.
    public bool CanReorderTracks => IsEditMode && !Editor.EditSession.IsLocked;

    public bool CanEdit => SelectedTrackCollection?.IsEditable ?? false;

    public bool ShowEditButton => CanEdit && !Editor.IsActive;

    public IReadOnlyList<object> Items => _items;

    protected override IReadOnlyList<object> PlayingRowItems => Items;

    protected override Guid? OpenCollectionId => SelectedTrackCollection?.CollectionId;

    // Every row here is an album track, so the base can drop another plugin's rating/loudness traffic
    // before it reaches the dispatcher.
    protected override SourceId? RowSource => AlbumFacetMapper.Source;

    /// <summary>
    ///     The open album's loudness-analysis readout — live while a run for <i>this</i> album is in flight,
    ///     idle otherwise. Shared with the retro track list (see <see cref="ScopedLoudnessStatusViewModel" />),
    ///     which follows its own collection the same way.
    /// </summary>
    public ScopedLoudnessStatusViewModel LoudnessStatus { get; }

    /// <summary>The footer's caption. Yields the centre to the readout above while an analysis runs.</summary>
    public string TrackCountLabel => Tracks.Count == 1 ? "1 track" : $"{Tracks.Count} tracks";

    public TrackCollection? SelectedTrackCollection { get; private set; }

    // Flat list of TrackViewModels — used for all editing / save logic.
    public ObservableCollection<TrackViewModel> Tracks { get; } = [];

    public void RebuildItems()
    {
        _items = TrackItemsBuilder.Build(Tracks, GetEffectiveDiscNumber);
        this.RaisePropertyChanged(nameof(Items));
    }

    public void SyncCollectionHeader()
    {
        CollectionName = SelectedTrackCollection?.Name ?? string.Empty;
        CollectionArtist = (SelectedTrackCollection as Models.Album)?.Artist ?? string.Empty;
        CollectionYear = (SelectedTrackCollection as Models.Album)?.Year ?? 0;
    }

    public void ResortTracks()
    {
        _reorder.Resort();
        RebuildItems();
    }

    // A drop lands the dragged row beside the row it was dropped on (and in that row's disc). The view
    // decides which side from the pointer position; everything downstream of that is the move itself.
    public void MoveTrackTo(TrackViewModel vm, TrackViewModel target, bool insertBefore)
    {
        if (_reorder.MoveTo(vm, target, insertBefore))
        {
            RebuildItems();
            Editor.EditSession.RaiseDirtyChanged();
        }
    }

    protected override void ClearSelection() => SelectedTrackIndex = -1;

    // Navigation entry (host calls this on the UI thread when an album is opened). The album passed
    // is a track-less summary, so the header/artwork render instantly while the tracks hydrate
    // asynchronously via the shared store and fade in — the view switches with no perceptible wait.
    public override void ShowCollection(TrackCollection collection, TrackId? focusTrackId)
    {
        if (collection is not Models.Album album)
        {
            return;
        }

        // Re-showing the album already open (transport "back to playing", or re-click): the tracks
        // are present and current, so just re-assert the selection — no reload, no re-fade, no
        // racing the realized ListBox.
        if (album.CollectionId == SelectedTrackCollection?.CollectionId && Tracks.Count > 0)
        {
            ReassertSelection(focusTrackId);
            return;
        }

        // New album: show the header immediately and blank the track area (faded out); tracks arrive
        // via LoadTracksAsync and fade in.
        Editor.Deactivate();
        SelectedTrackCollection = album;
        _trackSubscriptions.Clear();
        Tracks.Clear();
        RebuildItems();
        TracksOpacity = 0;
        this.RaisePropertyChanged(nameof(SelectedTrackCollection));
        this.RaisePropertyChanged(nameof(CanEdit));
        this.RaisePropertyChanged(nameof(ShowEditButton));
        SyncCollectionHeader();
        UpdateCurrentAlbumViewModel();

        FireAndForget.Run(() => LoadTracksAsync(album, focusTrackId), _logger);
    }

    private int GetEffectiveDiscNumber(TrackViewModel vm)
        => Editor.IsActive && int.TryParse(vm.EditDiscNumber, out var d) && d >= 1 ? d : vm.Track.DiscNumber;

    // index is the track's position in the shown collection (OrderedTracks), which the row list mirrors —
    // NOT AlbumTrack.Index, which is the tag track-number (1-based, often non-contiguous). The context
    // actions (enqueue) must carry the position that indexes the collection, or they'd act on the wrong track.
    private TrackViewModel CreateTrackViewModel(Models.AlbumTrack track, int index)
    {
        var vm = new TrackViewModel(track)
        {
            Format = _badgeRegistry.ForFileExtension(track.FilePath),
            ContextActions = SelectedTrackCollection is { } album ? _contextActions.Build(track, album, index) : []
        };
        var notLocked = this.WhenAnyValue(x => x.Editor.EditSession.IsLocked, locked => !locked);
        vm.MoveUpCommand = ReactiveCommand.Create(() => MoveTrackUp(vm), notLocked);
        vm.MoveDownCommand = ReactiveCommand.Create(() => MoveTrackDown(vm), notLocked);
        vm.OpenTrackSidecarEditorCommand = ReactiveCommand.Create(() => Editor.OpenTrackSidecarEditor(vm));
        vm.ShowInfoCommand = ReactiveCommand.CreateFromTask(async () =>
        {
            if (_mediaPoolService.GetById(vm.Track.MediaPoolId) is null)
            {
                return;
            }

            var absolutePath = _mediaPoolService.Resolve(vm.Track.MediaPoolId, vm.Track.FilePath);
            var sidecar = vm.ProposedSidecar ?? vm.OriginalSidecar ?? await _sidecarService.ReadAsync(absolutePath);
            await TrackInfoDialog.ShowAsync(vm, absolutePath, sidecar, CollectionName, CollectionArtist);
        });

        vm.Loudness = _loudnessService.GetLoudness(track.SourceId, track.Id);

        vm.Rating = _ratingService.GetRating(track.SourceId, track.Id);
        var persistRating =
            ReactiveCommand.CreateFromTask<int>(rating =>
                _ratingService.SetRatingAsync(track.SourceId, track.Id, rating));
        persistRating.ThrownExceptions.Subscribe(ex =>
            _logger.LogUiOperationFailed("persist track rating", ex));
        _trackSubscriptions.Add(persistRating);
        _trackSubscriptions.Add(vm.WhenAnyValue(x => x.Rating)
            .Skip(1)
            .DistinctUntilChanged()
            .InvokeCommand(persistRating));

        vm.IsFavourite = _favouriteService.IsFavourite(track.SourceId, track.Id);
        var persistFavourite =
            ReactiveCommand.CreateFromTask<bool>(favourite =>
                _favouriteService.SetFavouriteAsync(track.SourceId, track.Id, favourite));
        persistFavourite.ThrownExceptions.Subscribe(ex =>
            _logger.LogUiOperationFailed("persist track favourite", ex));
        _trackSubscriptions.Add(persistFavourite);
        _trackSubscriptions.Add(vm.WhenAnyValue(x => x.IsFavourite)
            .Skip(1)
            .DistinctUntilChanged()
            .InvokeCommand(persistFavourite));

        return vm;
    }

    private void MoveTrackUp(TrackViewModel vm)
    {
        if (_reorder.MoveUp(vm))
        {
            RebuildItems();
            Editor.EditSession.RaiseDirtyChanged();
        }
    }

    private void MoveTrackDown(TrackViewModel vm)
    {
        if (_reorder.MoveDown(vm))
        {
            RebuildItems();
            Editor.EditSession.RaiseDirtyChanged();
        }
    }

    private void RenumberTracks()
    {
        _reorder.Renumber();
        Editor.EditSession.RaiseDirtyChanged();
    }

    private void BackToAlbums()
    {
        NavigateBackToMediaPanels();
    }

    // Flash the header artwork when the album shown here finishes a rescan — the acknowledgement that the
    // context-menu action ran even if nothing changed. Filtered to the open album; the grid tile (a separate
    // VM instance) flashes via AlbumsPluginViewModel's own subscription.
    private void OnAlbumRescanCompleted(AlbumRescanCompletedEvent e)
    {
        OnUi(() =>
        {
            if (CurrentAlbumViewModel is { } vm && vm.Album.Id == e.Id)
            {
                vm.FlashArtwork();
            }
        });
    }

    // Flash the header artwork when a loudness analysis of the album shown here finishes — the same
    // acknowledgement the completed rescan gives. Filtered to the open album; the grid tile (a separate VM
    // instance) flashes via AlbumsPluginViewModel's own subscription.
    private void OnLoudnessAnalysisCompleted(ScopedLoudnessAnalysisCompletedEvent e)
    {
        if (e.SourceId != AlbumFacetMapper.Source || !AlbumId.TryParse(e.ScopeKey, out var albumId))
        {
            return;
        }

        OnUi(() =>
        {
            if (CurrentAlbumViewModel is { } vm && vm.Album.Id == albumId)
            {
                vm.FlashArtwork();
            }
        });
    }

    private void OnDeleteAlbumRequested(DeleteAlbumRequestEvent e)
    {
        if (e.Id == _currentAlbumViewModel?.Album.Id)
        {
            BackToAlbums();
        }
    }

    private void ItemDoubleClicked(int selectedTrackIndex)
    {
        if (SelectedTrackCollection is null)
        {
            return;
        }

        MessageBus.PublishTrackChange(SelectedTrackCollection, selectedTrackIndex);
    }

    // Hydrates the album's tracks on demand from the shared store and fades them in. Runs after the
    // header is already shown; bails if the user navigated elsewhere while the load was in flight.
    private async Task LoadTracksAsync(Models.Album album, TrackId? focusTrackId)
    {
        var hydrated = await _trackStore.GetHydratedItemAsync(album.CollectionId) as Models.Album;

        OnUi(() =>
        {
            if (SelectedTrackCollection?.CollectionId != album.CollectionId)
            {
                return;
            }

            if (hydrated is null)
            {
                TracksOpacity = 1;
                return;
            }

            // Become the hydrated album so playback/path resolution use its tracks; carry over the
            // summary's attached media pool if the hydrated copy lacks one.
            hydrated.MediaPool ??= album.MediaPool;
            SelectedTrackCollection = hydrated;
            _trackSubscriptions.Clear();
            Tracks.Clear();
            Tracks.AddRange(hydrated.OrderedTracks.Cast<Models.AlbumTrack>().Select((track, index) => CreateTrackViewModel(track, index)));
            RebuildItems();
            UpdateCurrentAlbumViewModel();
            ReassertSelection(focusTrackId);
            TracksOpacity = 1;
        });
    }

    // Resolves what the list shows after a (re-)open: a search "go to track" selects the requested row
    // and scrolls to it; otherwise the selection is cleared and the playing row — marked by the breathing
    // glow — is brought into view. Resets the backing field first so the setter always fires even when
    // the index is unchanged, and defers to Background so the ListBox has realized the new items.
    private void ReassertSelection(TrackId? focusTrackId)
    {
        var trackIndex = focusTrackId is { } id
            ? Tracks.Select((vm, i) => (vm, i)).FirstOrDefault(x => x.vm.Track.Id == id, (null!, -1)).i
            : -1;

        _selectedTrackIndex = int.MinValue;
        OnUi(
            () =>
            {
                SelectedTrackIndex = trackIndex;
                if (trackIndex >= 0)
                {
                    PlayingRow.RefreshGlow(Items, OpenCollectionId);
                    PlayingRow.ScrollTo(TrackItemsBuilder.TrackIndexToItemIndex(Items, trackIndex));
                }
                else
                {
                    PlayingRow.ScrollToPlaying(Items, OpenCollectionId);
                }
            },
            DispatcherPriority.Background);
    }

    // Live reload of the collection already open when a copy is broadcast with a changed track set (e.g.
    // remote browse). Track-less summary payloads (the host's open notification) are ignored here — they
    // carry no tracks to apply. Navigation goes through ShowCollection.
    private async Task TrackCollectionChangedAsync(MediaBrowserTrackCollectionChangedEvent e)
    {
        if (e.TrackCollection is not { } collection)
        {
            return;
        }

        try
        {
            await ReloadOpenAlbumAsync(collection);
        }
        catch (Exception ex)
        {
            _logger.LogUiOperationFailed("reload the open album", ex);
        }
    }

    // Re-hydrates and rebuilds the open album's track rows when a browse snapshot changes its track set.
    // Whether the rows already show exactly these tracks. By identity, not by count: a rescan that replaced
    // one file with another — a track re-ripped to a different format — leaves the count alone and still needs
    // the rows rebuilt, and a count check would leave a row naming a file no longer on disk.
    //
    // Order is deliberately not part of it. A re-broadcast of the same tracks in a different order stays the
    // cheap refresh it has always been, which is what keeps an unsaved drag-reorder from being pulled out from
    // under the user by an unrelated album update. Ids are unique within an album, so equal counts plus full
    // containment is set equality.
    private bool ShowsTheSameTracksAs(TrackCollectionSnapshot collection)
    {
        if (collection.OrderedTracks.Count != Tracks.Count)
        {
            return false;
        }

        var shown = Tracks.Select(row => row.Track.Id).ToHashSet();
        return collection.OrderedTracks.All(track => shown.Contains(track.Id));
    }

    // The snapshot's OrderedTracks are immutable TrackSnapshots frozen at the publish boundary, but the
    // editable rows need the live AlbumTrack (sidecar / fingerprint editing, rating write-back), so we
    // re-read the authoritative album by id from the store rather than reconstructing it from the frozen
    // copy — carry the id, re-hydrate the aggregate.
    private async Task ReloadOpenAlbumAsync(TrackCollectionSnapshot collection)
    {
        // Gate on the UI thread before touching the store: only the album already open here reloads, and
        // only when the track SET actually changed — a playing-track move re-broadcasts the same set and
        // must stay a cheap glow refresh, not a DB round-trip.
        var shouldReload = await RunOnUi(() =>
        {
            if (collection.CollectionId != SelectedTrackCollection?.CollectionId)
            {
                return false;
            }

            if (collection.OrderedTracks.Count == 0 || ShowsTheSameTracksAs(collection))
            {
                // No tracks to apply, or unchanged — just re-sync selection in case the ListBox reset.
                this.RaisePropertyChanged(nameof(SelectedItemIndex));
                return false;
            }

            return true;
        });

        if (!shouldReload)
        {
            return;
        }

        // Evict before reading. The store drops its own hydrated copy when the album's change event reaches
        // it, but that is a different subscriber on a different bus queue — for the event being handled here
        // there is no ordering between the two, so trusting the cache could hand back the copy from before
        // the change and rebuild the rows from it. Doing both here makes the pair ordered by construction.
        _trackStore.Invalidate(collection.CollectionId);
        if (await _trackStore.GetHydratedItemAsync(collection.CollectionId) is not Models.Album hydrated)
        {
            return;
        }

        // The bus delivers on a background thread; all access to the UI-bound Tracks collection must run on
        // the dispatcher, or it races the load lambda enumerating Tracks in RebuildItems.
        OnUi(() =>
        {
            // Become the hydrated album, exactly as the first open does. The rows are positions *into*
            // SelectedTrackCollection — that is what a play request carries — so rebuilding one without the
            // other publishes an index the collection no longer has, and the play is refused ("index 1 is
            // out of range for collection … with 1 track(s)") until the app is restarted. It stays a live
            // Models.Album, which is what the album operations downcast it to.
            hydrated.MediaPool ??= (SelectedTrackCollection as Models.Album)?.MediaPool;
            SelectedTrackCollection = hydrated;
            SyncCollectionHeader();
            UpdateCurrentAlbumViewModel();
            _trackSubscriptions.Clear();
            Tracks.Clear();
            Tracks.AddRange(hydrated.OrderedTracks.Cast<Models.AlbumTrack>().Select((track, index) => CreateTrackViewModel(track, index)));
            RebuildItems();
            // Clear the selection and bring the playing row (marked by the glow) into view, after the
            // ListBox has processed the new items.
            _selectedTrackIndex = int.MinValue;
            OnUi(
                () =>
                {
                    SelectedTrackIndex = -1;
                    PlayingRow.ScrollToPlaying(Items, OpenCollectionId);
                },
                DispatcherPriority.Background);
        });
    }

    private void UpdateCurrentAlbumViewModel()
    {
        if (SelectedTrackCollection is not Models.Album album)
        {
            CurrentAlbumViewModel = null;
            LoudnessStatus.Unwatch();
            return;
        }

        // Follow this album's loudness runs — including one already in flight, started from its grid tile
        // before it was opened. The scope key is the same album id the menu submits.
        LoudnessStatus.Watch(AlbumFacetMapper.Source, album.Id.ToString());

        var viewModel = _albumViewModelFactory(Models.AlbumSnapshot.From(album));

        // This instance heads the track list's own header menu, so its actions act on the rows selected
        // below it — unlike a grid tile's, which has no selection and means the whole album.
        viewModel.SelectedTrackIdsSource = () => SelectedTrackIds;
        CurrentAlbumViewModel = viewModel;
    }

    private async Task OnAlbumUpdatedAsync(AlbumUpdatedEvent e)
    {
        if (e.Album.CollectionId != SelectedTrackCollection?.CollectionId)
        {
            return;
        }

        OnUi(() =>
        {
            // Update fields in-place rather than swapping in the snapshot: SelectedTrackCollection must stay
            // the live Models.Album (its AlbumTrack instances back the track view models and any in-flight
            // playback), so we mirror the changed values onto it instead of replacing it.
            SelectedTrackCollection.Name = e.Album.Name;

            // Adopt the latest concurrency version so the next save checks against it — essential after a
            // conflict reload, otherwise the editor keeps its stale version and would conflict forever.
            // Artist/Year are album-only descriptors, so they're mirrored inside the Album cast too.
            if (SelectedTrackCollection is Models.Album current)
            {
                current.Artist = e.Album.Artist;
                current.Year = e.Album.Year;
                current.Version = e.Album.Version;

                // A background relocation (rename → move folder → delete the old one) commits new track file
                // paths and a new album folder. Adopt them onto the live album so playback and a subsequent
                // move resolve to the new location — and re-baseline the open edit session so the move isn't
                // mistaken for an unsaved edit. Without this the open view keeps pointing at the deleted old
                // folder until reopened. A metadata-only update carries identical paths (no-op).
                AlbumEditOperations.AdoptRelocation(current, e.Album, Editor.EditSession);

                // Genres can be filled in after the album opened (a MusicBrainz scan aggregates and
                // persists them on save). Mirror them onto the in-memory instance — which is also the
                // playing collection — so auto-mode EQ re-resolves without the album being reopened.
                if (!current.Genres.SequenceEqual(e.Album.Genres, StringComparer.OrdinalIgnoreCase))
                {
                    current.Genres = [..e.Album.Genres];
                    MessageBus.Publish(
                        new PlayingCollectionGenresChangedEvent(current.CollectionId, [..current.Genres]));
                }
            }

            SyncCollectionHeader();
            UpdateCurrentAlbumViewModel();
        });

        // The album's own fields are mirrored above; a rescan that found or lost a file also changed the
        // *track set*, which nothing here was rebuilding — the new track stayed invisible until the view was
        // closed and reopened. Reload it through the one path that keeps the rows and the collection behind
        // them in step; its count guard makes a metadata-only update (identical track set, e.g. a rename or a
        // relocation) the no-op it already was.
        await ReloadOpenAlbumAsync(e.Album);
    }
}