// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.UI;
using Aurena.UI.Icons;
using Aurena.UI.TrackList;
using Avalonia.Threading;
using IconPacks.Avalonia.PhosphorIcons;
using Playlists.Plugin.Data.Models;
using Playlists.Plugin.Events;
using Playlists.Plugin.Shared;
using ReactiveUI;

namespace Playlists.Plugin.TrackList;

public class PlaylistTrackListViewModel : ReactiveObject, IPluginDetailsViewModel
{
    private readonly IDispatcher _dispatcher;
    private readonly IMemoryMessageBus _messageBus;
    private readonly PlayingRowPresenter _playingRow;
    private string _editingPlaylistName = string.Empty;
    private bool _isRenamingPlaylist;

    private List<PlaylistTrackItemViewModel> _items = [];
    private string _selectedPlaylistName = string.Empty;
    private int _selectedTrackIndex;

    public PlaylistTrackListViewModel(
        IMemoryMessageBus messageBus,
        IAudioPlayService audioPlayService,
        IDispatcher dispatcher)
    {
        _messageBus = messageBus;
        _dispatcher = dispatcher;
        _playingRow = new PlayingRowPresenter(audioPlayService);

        // Navigation comes through ShowCollection (called directly by the host); live edits to the
        // open playlist arrive via PlaylistUpdatedEvent. So this VM no longer needs to observe the
        // collection-change broadcast.
        _messageBus.Subscribe<PlaylistUpdatedEvent>(PlaylistUpdated);
        _messageBus.Subscribe<TrackChangedEvent>(TrackChanged);
        _messageBus.Subscribe<MediaPlayerStateChangedEvent>(_ =>
            _dispatcher.Post(() => _playingRow.RefreshGlow(Items, OpenCollectionId)));

        BackToMainViewCommand = ReactiveCommand.Create(BackToPlaylists);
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
        get => _isRenamingPlaylist;
        private set => this.RaiseAndSetIfChanged(ref _isRenamingPlaylist, value);
    }

    public string EditingPlaylistName
    {
        get => _editingPlaylistName;
        set => this.RaiseAndSetIfChanged(ref _editingPlaylistName, value);
    }

    public string SelectedPlaylistName
    {
        get => _selectedPlaylistName;
        private set => this.RaiseAndSetIfChanged(ref _selectedPlaylistName, value);
    }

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

    // The view subscribes to scroll the playing (or focused) row into view; the presenter raises it.
    public IObservable<int> ScrollToItemIndex => _playingRow.ScrollToItemIndex;

    private Guid? OpenCollectionId => SelectedTrackCollection?.CollectionId;

    // The header glyph mirrors the grid tile: built-in → star, smart → cog, manual → playlist-music.
    public IconDescriptor TypeIcon => SelectedTrackCollection is Playlist playlist
        ? playlist switch
        {
            { IsBuiltIn: true } => PackIconPhosphorIconsKind.Star,
            { IsSmart: true } => PackIconPhosphorIconsKind.GearSix,
            _ => PackIconPhosphorIconsKind.Playlist
        }
        : PackIconPhosphorIconsKind.Playlist;

    // Navigation load: the host calls this directly (on the UI thread) so the playlist is loaded
    // before the Tracks view is shown.
    public void ShowCollection(TrackCollection collection, TrackId? focusTrackId)
    {
        if (collection is not Playlist playlist)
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
            SetItems(playlist.OrderedTracks.Select((t, i) => new PlaylistTrackItemViewModel(t, i + 1)));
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
        _dispatcher.Post(
            () =>
            {
                SelectedTrackIndex = targetIndex;
                if (targetIndex >= 0)
                {
                    _playingRow.RefreshGlow(Items, OpenCollectionId);
                    _playingRow.ScrollTo(targetIndex);
                }
                else
                {
                    _playingRow.ScrollToPlaying(Items, OpenCollectionId);
                }
            },
            DispatcherPriority.Background);
    }

    private void SetItems(IEnumerable<PlaylistTrackItemViewModel> items)
    {
        _items = items.ToList();
        this.RaisePropertyChanged(nameof(Items));
    }

    private void BackToPlaylists()
    {
        _messageBus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.MediaPanels));
    }

    private void ItemDoubleClicked(int selectedTrackIndex)
    {
        if (SelectedTrackCollection is null)
        {
            return;
        }

        _messageBus.PublishTrackChange(SelectedTrackCollection, selectedTrackIndex);
    }

    public void AddTrack(ITrack track)
    {
        if (SelectedTrackCollection is not Playlist playlist)
        {
            return;
        }

        var playlistTrack = PlaylistTrack.Describing(track);
        playlistTrack.Index = playlist.PlaylistTracks.Count;
        playlist.PlaylistTracks.Add(playlistTrack);
        _messageBus.Publish(new SavePlaylistEvent(playlist));
    }

    public void MoveTrack(PlaylistTrackItemViewModel oldItem, PlaylistTrackItemViewModel? targetItem, bool insertBefore)
    {
        if (SelectedTrackCollection is not Playlist playlist)
        {
            return;
        }

        if (TrackReorder.Plan(_items, oldItem, targetItem, insertBefore) is not { } move)
        {
            return;
        }

        var reordered = _items.ToList();
        reordered.RemoveAt(move.OldIndex);
        reordered.Insert(move.NewIndex, oldItem);

        // Re-derive each track's Index from its new row position in one pass. Build a lookup once instead
        // of scanning PlaylistTracks per row (the old nested FirstOrDefault was O(n²) on every drag). A
        // track id can appear once in the list, so keying on the first occurrence preserves the prior
        // match semantics.
        var byTrackId = playlist.PlaylistTracks
            .GroupBy(p => p.TrackId)
            .ToDictionary(g => g.Key, g => g.First());

        for (var i = 0; i < reordered.Count; i++)
        {
            if (byTrackId.TryGetValue(reordered[i].Track.Id.ToString(), out var pt))
            {
                pt.Index = i;
            }
        }

        _messageBus.Publish(new SavePlaylistEvent(playlist));
    }

    private void PlaylistUpdated(PlaylistUpdatedEvent e)
    {
        if (SelectedTrackCollection is null || e.Playlist.CollectionId != SelectedTrackCollection.CollectionId)
        {
            return;
        }

        var playlist = e.Playlist;

        _dispatcher.Post(() =>
        {
            SelectedTrackCollection = playlist;
            SelectedPlaylistName = playlist.Name;
            this.RaisePropertyChanged(nameof(SelectedTrackCollection));
            SetItems(playlist.OrderedTracks.Select((t, i) => new PlaylistTrackItemViewModel(t, i + 1)));

            // The rebuild reset the ListBox selection; clear it and bring the playing row (marked by the
            // glow) back into view.
            _selectedTrackIndex = int.MinValue;
            SelectedTrackIndex = -1;
            _playingRow.ScrollToPlaying(Items, OpenCollectionId);
        });
    }

    private void TrackChanged(TrackChangedEvent e)
    {
        // Delivered off the UI thread; the presenter reads Items, so marshal it onto the dispatcher. A
        // skip clears the selection — the breathing glow, not the selection, marks the playing row.
        _dispatcher.Post(() => _playingRow.FollowPlayback(Items, OpenCollectionId, () => SelectedTrackIndex = -1));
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

        if (SelectedTrackCollection is Playlist playlist)
        {
            playlist.Name = EditingPlaylistName;
            SelectedPlaylistName = EditingPlaylistName;
            _messageBus.Publish(new SavePlaylistEvent(playlist));
        }

        IsRenamingPlaylist = false;
    }

    private void CancelRenamePlaylist()
    {
        IsRenamingPlaylist = false;
    }
}