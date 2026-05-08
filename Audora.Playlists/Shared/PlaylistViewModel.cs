// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Windows.Input;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Playlists.Editor;
using Audora.Playlists.Events;
using Audora.Playlists.Models;
using ReactiveUI;

namespace Audora.Playlists;

public class PlaylistViewModel : ReactiveObject
{
    private readonly IMemoryMessageBus _messageBus;
    private string _editingName = string.Empty;
    private bool _isRenaming;

    private Playlist _playlist;

    public PlaylistViewModel(IMemoryMessageBus messageBus, Playlist playlist)
    {
        _messageBus = messageBus;

        _playlist = playlist;
        PlaylistSelectedCommand = ReactiveCommand.Create(PlaylistSelected);
        BeginRenameCommand = ReactiveCommand.Create(BeginRename);
        CommitRenameCommand = ReactiveCommand.Create(CommitRename);
        CancelRenameCommand = ReactiveCommand.Create(CancelRename);
    }

    public Playlist Playlist
    {
        get => _playlist;
        set
        {
            _playlist = value;
            this.RaisePropertyChanged();
            this.RaisePropertyChanged(nameof(Name));
        }
    }

    public ICommand PlaylistSelectedCommand { get; }

    public ICommand BeginRenameCommand { get; }

    public ICommand CommitRenameCommand { get; }

    public ICommand CancelRenameCommand { get; }

    public bool IsRenaming
    {
        get => _isRenaming;
        private set => this.RaiseAndSetIfChanged(ref _isRenaming, value);
    }

    public string EditingName
    {
        get => _editingName;
        set => this.RaiseAndSetIfChanged(ref _editingName, value);
    }

    public string Name => Playlist.Name;

    public void UpdatePlaylist(Playlist updatedPlaylist)
    {
        _playlist = updatedPlaylist;
    }

    public void SyncTracks(ObservableCollection<TrackItemViewModel> tracks)
    {
        _playlist.SyncTracks(tracks.Select(x => x.PlaylistTrack).ToList());
    }

    private void PlaylistSelected()
    {
        // These two publishes are safe as sequential fire-and-forget because their handlers
        // touch independent state (track data vs. view type). If a future subscriber to
        // MediaBrowserTrackCollectionChangedEvent also mutates _selectedMediaBrowserView,
        // consolidate both into a single event (see NavigateToPlayingCollectionEvent pattern).
        _messageBus.Publish(new MediaBrowserTrackCollectionChangedEvent(Playlist));
        _messageBus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.Tracks));
    }

    private void BeginRename()
    {
        EditingName = Playlist.Name;
        IsRenaming = true;
    }

    private void CommitRename()
    {
        if (IsRenaming && !string.IsNullOrWhiteSpace(EditingName))
        {
            Playlist.Name = EditingName;
            this.RaisePropertyChanged(nameof(Name));
            _messageBus.Publish(new PlaylistUpdatedEvent(Playlist));
        }

        IsRenaming = false;
    }

    private void CancelRename()
    {
        IsRenaming = false;
    }
}