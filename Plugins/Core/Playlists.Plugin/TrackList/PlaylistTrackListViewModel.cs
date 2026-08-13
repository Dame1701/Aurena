// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Windows.Input;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Events;
using Aurena.Core.Extensions;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.UI.Icons;
using Aurena.UI.TrackList;
using Avalonia.Threading;
using IconPacks.Avalonia.PhosphorIcons;
using Microsoft.Extensions.Logging;
using Playlists.Plugin.Data.Models;
using Playlists.Plugin.Events;
using Playlists.Plugin.Shared;
using ReactiveUI;

namespace Playlists.Plugin.TrackList;

public class PlaylistTrackListViewModel : TrackDetailsViewModelBase
{

    private readonly TrackContextActions _contextActions;
    private readonly IFavouriteService _favouriteService;
    private readonly ILogger<PlaylistTrackListViewModel> _logger;
    private readonly Func<TrackCollectionSnapshot, PlaylistViewModel>? _playlistFactory;
    private readonly IRatingService _ratingService;
    private readonly CompositeDisposable _trackSubscriptions = new();

    private List<PlaylistTrackItemViewModel> _items = [];
    private int _selectedTrackIndex;

    public PlaylistTrackListViewModel(
        IMemoryMessageBus messageBus,
        IAudioPlayService audioPlayService,
        IDispatcher dispatcher,
        TrackContextActions contextActions,
        IRatingService ratingService,
        IFavouriteService favouriteService,
        ILogger<PlaylistTrackListViewModel> logger,
        Func<TrackCollectionSnapshot, PlaylistViewModel>? playlistFactory = null)
        : base(messageBus, audioPlayService, dispatcher)
    {
        _contextActions = contextActions;
        _ratingService = ratingService;
        _favouriteService = favouriteService;
        _logger = logger;
        _playlistFactory = playlistFactory;

        // Navigation comes through ShowCollection (called directly by the host); live edits to the
        // open playlist arrive via PlaylistUpdatedEvent. So this VM no longer needs to observe the
        // collection-change broadcast. Track-change / player-state glow is handled by the base.
        MessageBus.Subscribe<PlaylistUpdatedEvent>(PlaylistUpdated);
        MessageBus.Subscribe<PlaylistRemovedEvent>(PlaylistRemoved);

        // Rating/favourite are the song's, not the row's — a change from any view (or a Subsonic client)
        // reflects on every matching row. Playlist rows span multiple sources, so match on SourceId+Id
        // (unlike the album/retro lists, which filter to their single source).
        MessageBus.Subscribe<TrackRatingChangedEvent>(OnTrackRatingChanged);
        MessageBus.Subscribe<TrackFavouriteChangedEvent>(OnTrackFavouriteChanged);

        BackToMainViewCommand = ReactiveCommand.Create(NavigateBackToMediaPanels);
        ItemDoubleClickedCommand = ReactiveCommand.Create<int>(ItemDoubleClicked);
        BeginRenamePlaylistCommand = ReactiveCommand.Create(BeginRenamePlaylist);
        CommitRenamePlaylistCommand = ReactiveCommand.Create(CommitRenamePlaylist);
        CancelRenamePlaylistCommand = ReactiveCommand.Create(CancelRenamePlaylist);
    }

    public ICommand BackToMainViewCommand { get; }
    public ICommand ItemDoubleClickedCommand { get; }
    public ICommand BeginRenamePlaylistCommand { get; }
    public ICommand CommitRenamePlaylistCommand { get; }
    public ICommand CancelRenamePlaylistCommand { get; }

    public bool IsRenamingPlaylist
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string EditingPlaylistName
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string SelectedPlaylistName
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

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

    public int SelectedItemIndex
    {
        get => _selectedTrackIndex;
        set
        {
            if (value >= 0)
            {
                SelectedTrackIndex = value;
            }
        }
    }

    public TrackCollection? SelectedTrackCollection { get; private set; }
    public IReadOnlyList<PlaylistTrackItemViewModel> Items => _items;

    /// <summary>
    ///     The open playlist as a grid-style view-model, purely so the header's context-menu button has the
    ///     same <c>ContextActions</c> the grid tile does — one contributed "Export…" entry, or none. Null until
    ///     a playlist is shown, or when no factory was supplied (no contributed actions to host). Rebuilt on
    ///     each open; the action re-resolves the playlist fresh when run.
    /// </summary>
    public PlaylistViewModel? CurrentPlaylistViewModel
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    protected override IReadOnlyList<object> PlayingRowItems => Items;

    protected override Guid? OpenCollectionId => SelectedTrackCollection?.CollectionId;

    // The header glyph mirrors the grid tile: built-in → star, smart → cog, manual → playlist-music. An
    // imported playlist keeps the ordinary glyph and is marked by the corner "linked" overlay instead.
    public IconDescriptor TypeIcon => SelectedTrackCollection is PlaylistSnapshot playlist
        ? playlist switch
        {
            { IsBuiltIn: true } => PackIconPhosphorIconsKind.Star,
            { IsSmart: true } => PackIconPhosphorIconsKind.GearSix,
            _ => PackIconPhosphorIconsKind.Playlist
        }
        : PackIconPhosphorIconsKind.Playlist;

    // Marks an imported (linked) playlist — drives the small link overlay on the header artwork, mirroring
    // the grid tile.
    public bool IsImportedPlaylist => SelectedTrackCollection is PlaylistSnapshot { IsImported: true };

    public IconDescriptor LinkedOverlayIcon => PackIconPhosphorIconsKind.LinkSimple;

    // The physical location the open playlist is linked to (its imported .m3u8), shown in accent on the
    // overlay's tooltip after a "Linked to: " prefix. Empty for a library playlist.
    public string LinkedToPath =>
        SelectedTrackCollection is PlaylistSnapshot { ImportedFromPath: { } path } ? path : string.Empty;

    protected override void ClearSelection() => SelectedTrackIndex = -1;

    // Navigation load: the host calls this directly (on the UI thread) so the playlist is loaded
    // before the Tracks view is shown.
    public override void ShowCollection(TrackCollection collection, TrackId? focusTrackId)
    {
        if (collection is not PlaylistSnapshot playlist)
        {
            return;
        }

        // Re-opening the playlist already shown (e.g. transport "back to playing"): don't rebuild —
        // just re-assert the selection so the ListBox reflects the playing track.
        var sameCollection = playlist.CollectionId == SelectedTrackCollection?.CollectionId
                             && playlist.OrderedTracks.Count == _items.Count;
        if (!sameCollection)
        {
            SelectedTrackCollection = playlist;
            SelectedPlaylistName = playlist.Name;
            this.RaisePropertyChanged(nameof(TypeIcon));
            this.RaisePropertyChanged(nameof(IsImportedPlaylist));
            this.RaisePropertyChanged(nameof(LinkedToPath));
            SetItems(playlist.OrderedTracks.Select((t, i) => CreateItem(t, playlist, i)));
            RebuildHeaderMenu(playlist);
        }

        ReassertSelection(focusTrackId);

        this.RaisePropertyChanged(nameof(SelectedTrackCollection));
    }

    // Resolves what the list shows after a (re-)open: a search "go to track" selects the requested row
    // and scrolls to it; otherwise the selection is cleared and the playing row — marked by the breathing
    // glow — is brought into view. Defers to Background so the ListBox has realized the new items.
    private void ReassertSelection(TrackId? focusTrackId)
    {
        var targetIndex = focusTrackId is { } id
            ? _items.Select((vm, i) => (vm, i)).FirstOrDefault(x => x.vm.Track.Id == id, (null!, -1)).i
            : -1;

        _selectedTrackIndex = int.MinValue;
        OnUi(
            () =>
            {
                SelectedTrackIndex = targetIndex;
                if (targetIndex >= 0)
                {
                    PlayingRow.RefreshGlow(Items, OpenCollectionId);
                    PlayingRow.ScrollTo(targetIndex);
                }
                else
                {
                    PlayingRow.ScrollToPlaying(Items, OpenCollectionId);
                }
            },
            DispatcherPriority.Background);
    }

    // Wraps the open playlist in the same view-model the grid tile uses, so the header context menu is built
    // from exactly the same contributed actions. Null factory means no plugin contributes a collection action,
    // so there is no menu to host.
    private void RebuildHeaderMenu(PlaylistSnapshot playlist)
        => CurrentPlaylistViewModel = _playlistFactory?.Invoke(playlist);

    private void SetItems(IEnumerable<PlaylistTrackItemViewModel> items)
    {
        // Drop the previous rows' rating/favourite persist subscriptions before the new rows — built lazily
        // by CreateItem as this enumerable is materialised — register theirs.
        _trackSubscriptions.Clear();
        _items = items.ToList();
        this.RaisePropertyChanged(nameof(Items));
    }

    // Builds a row and wires its rating + favourite to the cross-cutting Core services: hydrate the current
    // value, then persist edits back (the WhenAnyValue write-back and the bus handlers below can't loop —
    // DistinctUntilChanged swallows a value already equal to the incoming one). Both are the song's state,
    // so an edit here updates it wherever the track appears (album/retro/other playlists) live via the bus.
    private PlaylistTrackItemViewModel CreateItem(ITrack track, TrackCollection collection, int index)
    {
        var vm = new PlaylistTrackItemViewModel(track, index + 1, _contextActions.Build(track, collection, index))
        {
            Rating = _ratingService.GetRating(track.SourceId, track.Id),
            IsFavourite = _favouriteService.IsFavourite(track.SourceId, track.Id)
        };

        var persistRating = ReactiveCommand.CreateFromTask<int>(
            rating => _ratingService.SetRatingAsync(track.SourceId, track.Id, rating));
        persistRating.ThrownExceptions.Subscribe(ex =>
            _logger.LogUiOperationFailed("persist track rating", ex));
        _trackSubscriptions.Add(persistRating);
        _trackSubscriptions.Add(vm.WhenAnyValue(x => x.Rating)
            .Skip(1)
            .DistinctUntilChanged()
            .InvokeCommand(persistRating));

        var persistFavourite = ReactiveCommand.CreateFromTask<bool>(
            favourite => _favouriteService.SetFavouriteAsync(track.SourceId, track.Id, favourite));
        persistFavourite.ThrownExceptions.Subscribe(ex =>
            _logger.LogUiOperationFailed("persist track favourite", ex));
        _trackSubscriptions.Add(persistFavourite);
        _trackSubscriptions.Add(vm.WhenAnyValue(x => x.IsFavourite)
            .Skip(1)
            .DistinctUntilChanged()
            .InvokeCommand(persistFavourite));

        return vm;
    }

    private void OnTrackRatingChanged(TrackRatingChangedEvent e) => OnUi(() =>
    {
        foreach (var item in _items.Where(i => i.Track.SourceId == e.SourceId && i.Track.Id == e.TrackId))
        {
            item.Rating = e.Rating;
        }
    });

    private void OnTrackFavouriteChanged(TrackFavouriteChangedEvent e) => OnUi(() =>
    {
        foreach (var item in _items.Where(i => i.Track.SourceId == e.SourceId && i.Track.Id == e.TrackId))
        {
            item.IsFavourite = e.IsFavourite;
        }
    });

    private void ItemDoubleClicked(int selectedTrackIndex)
    {
        if (SelectedTrackCollection is null)
        {
            return;
        }

        MessageBus.PublishTrackChange(SelectedTrackCollection, selectedTrackIndex);
    }

    public void AddTrack(ITrack track)
    {
        if (SelectedTrackCollection is not PlaylistSnapshot snapshot)
        {
            return;
        }

        var rows = snapshot.Rows.Add(PlaylistTrackSnapshot.Describing(track, snapshot.Rows.Length));
        MessageBus.Publish(new SavePlaylistEvent(snapshot.ToWrite(tracks: rows)));
    }

    public void MoveTrack(PlaylistTrackItemViewModel oldItem, PlaylistTrackItemViewModel? targetItem, bool insertBefore)
    {
        if (SelectedTrackCollection is not PlaylistSnapshot snapshot)
        {
            return;
        }

        if (TrackReorder.Plan(_items, oldItem, targetItem, insertBefore) is not { } move)
        {
            return;
        }

        // _items and snapshot.Rows are parallel (both ordered by index), so the move plan applies directly
        // to the rows; re-derive each Index from the new position.
        var rows = snapshot.Rows.ToList();
        var moved = rows[move.OldIndex];
        rows.RemoveAt(move.OldIndex);
        rows.Insert(move.NewIndex, moved);

        MessageBus.Publish(new SavePlaylistEvent(
            snapshot.ToWrite(tracks:
            [
                .. rows.Select((r, i) => r with
                {
                    Index = i
                })
            ])));
    }

    // The open playlist was deleted (e.g. an imported one removed from its own header menu). Staying on a
    // detail view for a playlist that no longer exists would leave a stale, empty list, so step back to the
    // grid.
    private void PlaylistRemoved(PlaylistRemovedEvent e)
    {
        if (SelectedTrackCollection is PlaylistSnapshot playlist && playlist.Id == e.Id)
        {
            OnUi(NavigateBackToMediaPanels);
        }
    }

    private void PlaylistUpdated(PlaylistUpdatedEvent e)
    {
        if (SelectedTrackCollection is null || e.Playlist.CollectionId != SelectedTrackCollection.CollectionId)
        {
            return;
        }

        var playlist = e.Playlist;

        OnUi(() =>
        {
            SelectedTrackCollection = playlist;
            SelectedPlaylistName = playlist.Name;
            this.RaisePropertyChanged(nameof(SelectedTrackCollection));
            SetItems(playlist.OrderedTracks.Select((t, i) => CreateItem(t, playlist, i)));
            RebuildHeaderMenu(playlist);

            // The rebuild reset the ListBox selection; clear it and bring the playing row (marked by the
            // glow) back into view.
            _selectedTrackIndex = int.MinValue;
            SelectedTrackIndex = -1;
            PlayingRow.ScrollToPlaying(Items, OpenCollectionId);
        });
    }

    private void BeginRenamePlaylist()
    {
        if (SelectedTrackCollection is null)
        {
            return;
        }

        EditingPlaylistName = SelectedTrackCollection.Name;
        IsRenamingPlaylist = true;
    }

    private void CommitRenamePlaylist()
    {
        if (!IsRenamingPlaylist || string.IsNullOrWhiteSpace(EditingPlaylistName))
        {
            IsRenamingPlaylist = false;
            return;
        }

        if (SelectedTrackCollection is PlaylistSnapshot snapshot)
        {
            SelectedPlaylistName = EditingPlaylistName;
            MessageBus.Publish(new SavePlaylistEvent(snapshot.ToWrite(EditingPlaylistName)));
        }

        IsRenamingPlaylist = false;
    }

    private void CancelRenamePlaylist()
    {
        IsRenamingPlaylist = false;
    }
}