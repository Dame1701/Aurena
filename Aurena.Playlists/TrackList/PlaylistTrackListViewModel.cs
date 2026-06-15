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
using Aurena.Playlists.Events;
using Aurena.Playlists.Models;
using Aurena.UI;
using Aurena.UI.Threading;
using Avalonia.Threading;
using ReactiveUI;

namespace Aurena.Playlists.TrackList;

public class PlaylistTrackListViewModel : ReactiveObject, IPluginDetailsViewModel
{
    private readonly IAudioPlayService _audioPlayService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IDispatcher _dispatcher;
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
        _audioPlayService = audioPlayService;
        _dispatcher = dispatcher;

        // Navigation comes through ShowCollection (called directly by the host); live edits to the
        // open playlist arrive via PlaylistUpdatedEvent. So this VM no longer needs to observe the
        // collection-change broadcast.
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
    public IReadOnlyList<PlaylistTrackItemViewModel> Items => _items;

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
            SetItems(playlist.OrderedTracks.Select((t, i) => new PlaylistTrackItemViewModel(t, i + 1)));
        }

        var targetIndex = focusTrackId.HasValue
            ? _items.Select((vm, i) => (vm, i)).FirstOrDefault(x => x.vm.Track.Id == focusTrackId.Value).i
            : _audioPlayService.PlayingTrackIndex;
        _selectedTrackIndex = -1;
        _dispatcher.Post(() => SelectedTrackIndex = targetIndex, DispatcherPriority.Background);

        this.RaisePropertyChanged(nameof(SelectedTrackCollection));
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

        _messageBus.Publish(new MediaEngineTrackChangedEvent(SelectedTrackCollection, selectedTrackIndex));
    }

    public void AddTrack(ITrack track)
    {
        if (SelectedTrackCollection is not Playlist playlist)
        {
            return;
        }

        var playlistTrack = new PlaylistTrack(track.SourceId, track.Id.ToString())
        {
            Index = playlist.PlaylistTracks.Count,
            ResolvedTrack = track
        };
        playlist.PlaylistTracks.Add(playlistTrack);
        _messageBus.Publish(new SavePlaylistEvent(playlist));
    }

    public void MoveTrack(PlaylistTrackItemViewModel oldItem, PlaylistTrackItemViewModel? targetItem, bool insertBefore)
    {
        if (SelectedTrackCollection is not Playlist playlist)
        {
            return;
        }

        var oldIndex = _items.IndexOf(oldItem);
        if (oldIndex < 0)
        {
            return;
        }

        var reordered = _items.ToList();

        if (targetItem is null || targetItem == oldItem)
        {
            if (targetItem is null)
            {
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

            if (_audioPlayService.PlayingTrackCollection?.CollectionId == playlist.CollectionId)
            {
                var newIdx = _audioPlayService.PlayingTrackIndex;
                if (newIdx >= 0 && newIdx < Items.Count)
                {
                    _selectedTrackIndex = -1;
                    SelectedTrackIndex = newIdx;
                }
            }
        });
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