// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Windows.Input;
using Audora.Core;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.UI;
using Avalonia.Threading;
using Playlist.Plugin.Events;
using Playlist.Plugin.Models;
using ReactiveUI;

namespace Playlist.Plugin.TrackList;

public class PlaylistTrackListViewModel : ReactiveObject, IPluginDetailsViewModel
{
    private readonly IAudioPlayService _audioPlayService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly ITrackStore _trackStore;
    private string _editingPlaylistName = string.Empty;
    private bool _isRenamingPlaylist;
    private string _selectedPlaylistName = string.Empty;
    private int _selectedTrackIndex;

    public PlaylistTrackListViewModel(
        IMemoryMessageBus messageBus,
        IAudioPlayService audioPlayService,
        ITrackStore trackStore)
    {
        _trackStore = trackStore;
        _messageBus = messageBus;
        _audioPlayService = audioPlayService;

        _messageBus.Subscribe<MediaBrowserTrackCollectionChangedEvent>(TrackCollectionChanged)
            .BindToApplicationLifetime();
        _messageBus.Subscribe<PlaylistUpdatedEvent>(PlaylistUpdated).BindToApplicationLifetime();
        _messageBus.Subscribe<TrackChangedEvent>(TrackChanged).BindToApplicationLifetime();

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

    private List<PlaylistTrackItemViewModel> _items = [];
    public IReadOnlyList<PlaylistTrackItemViewModel> Items => _items;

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

        _messageBus.Publish(new MediaEngineTrackChangedEvent(SelectedTrackCollection, selectedTrackIndex));
    }

    private void TrackCollectionChanged(MediaBrowserTrackCollectionChangedEvent e)
    {
        if (e.TrackCollection is not Models.Playlist playlist)
        {
            return;
        }

        ResolveTrackPaths(playlist);
        SelectedTrackCollection = playlist;
        SelectedPlaylistName = playlist.Name;
        SetItems(playlist.OrderedTracks.Select(t => new PlaylistTrackItemViewModel(t)));

        // Reset the backing index so the setter always fires PropertyChanged, even if the
        // playing track index hasn't changed since the last visit (Items.Clear resets the
        // ListBox to SelectedIndex -1 and the guard would otherwise swallow the re-apply).
        _selectedTrackIndex = -1;
        Dispatcher.UIThread.Post(
            () => SelectedTrackIndex = _audioPlayService.PlayingTrackIndex,
            DispatcherPriority.Background);

        this.RaisePropertyChanged(nameof(SelectedTrackCollection));
    }

    public void AddTrack(Track track)
    {
        if (SelectedTrackCollection is not Models.Playlist playlist)
        {
            return;
        }

        var playlistTrack = new PlaylistTrack(track) { Index = playlist.PlaylistTracks.Count };
        playlist.PlaylistTracks.Add(playlistTrack);
        _messageBus.Publish(new PlaylistUpdatedEvent(playlist));
    }

    public void MoveTrack(PlaylistTrackItemViewModel oldItem, PlaylistTrackItemViewModel? targetItem, bool insertBefore)
    {
        if (SelectedTrackCollection is not Models.Playlist playlist)
        {
            return;
        }

        var oldIndex = _items.IndexOf(oldItem);
        if (oldIndex < 0)
        {
            return;
        }

        // Compute the new order without touching Items — let PlaylistUpdated rebuild the list
        // after the drop completes. Mutating Items here while the drag is still active causes
        // Avalonia to arrange items with stale layout state ("Invalid Arrange rectangle").
        var reordered = _items.ToList();

        if (targetItem is null || targetItem == oldItem)
        {
            if (targetItem is null)
            {
                // Dropped in empty space → move to end
                if (oldIndex == reordered.Count - 1)
                {
                    return;
                }

                reordered.RemoveAt(oldIndex);
                reordered.Add(oldItem);
            }
            else
            {
                return;
            }
        }
        else
        {
            var targetIndex = _items.IndexOf(targetItem);
            if (targetIndex < 0)
            {
                return;
            }

            var insertIndex = insertBefore ? targetIndex : targetIndex + 1;
            reordered.RemoveAt(oldIndex);
            if (oldIndex < insertIndex)
            {
                insertIndex--;
            }

            reordered.Insert(Math.Clamp(insertIndex, 0, reordered.Count), oldItem);
        }

        for (var i = 0; i < reordered.Count; i++)
        {
            var pt = playlist.PlaylistTracks.FirstOrDefault(p => p.Track.Id == reordered[i].Track.Id);
            if (pt is not null)
            {
                pt.Index = i;
            }
        }

        _messageBus.Publish(new PlaylistUpdatedEvent(playlist));
    }

    private void PlaylistUpdated(PlaylistUpdatedEvent e)
    {
        if (SelectedTrackCollection is null || e.Playlist.CollectionId != SelectedTrackCollection.CollectionId)
        {
            return;
        }

        var playlist = e.Playlist;
        ResolveTrackPaths(playlist);

        // Post to the UI thread so this runs after the current drop handler returns,
        // avoiding layout invalidation ("Invalid Arrange rectangle") from mutating
        // the collection while Avalonia's drag machinery is still active.
        Dispatcher.UIThread.Post(() =>
        {
            SelectedTrackCollection = playlist;
            SelectedPlaylistName = playlist.Name;
            this.RaisePropertyChanged(nameof(SelectedTrackCollection));
            SetItems(playlist.OrderedTracks.Select(t => new PlaylistTrackItemViewModel(t)));

            // Re-sync the "now playing" highlight after a reorder.
            if (_audioPlayService.PlayingTrackCollection?.CollectionId == playlist.CollectionId)
            {
                var newIdx = _audioPlayService.PlayingTrackIndex;
                if (newIdx >= 0 && newIdx < Items.Count)
                {
                    // Reset backing field so the setter always fires PropertyChanged even
                    // when the index hasn't changed (Items.Clear reset the ListBox to -1).
                    _selectedTrackIndex = -1;
                    SelectedTrackIndex = newIdx;
                }
            }
        });
    }

    private void ResolveTrackPaths(Models.Playlist playlist)
    {
        foreach (var track in playlist.OrderedTracks)
        {
            if (!Path.IsPathRooted(track.FilePath))
            {
                var resolved = _trackStore.ResolveTrackFilePath(track.Id);
                if (resolved is not null)
                {
                    track.FilePath = resolved;
                }
            }
        }
    }

    private void TrackChanged(TrackChangedEvent e)
    {
        SelectedTrackIndex = e.TrackIndex;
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

        if (SelectedTrackCollection is Models.Playlist playlist)
        {
            playlist.Name = EditingPlaylistName;
            SelectedPlaylistName = EditingPlaylistName;
            _messageBus.Publish(new PlaylistUpdatedEvent(playlist));
        }

        IsRenamingPlaylist = false;
    }

    private void CancelRenamePlaylist()
    {
        IsRenamingPlaylist = false;
    }
}