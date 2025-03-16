// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.ObjectModel;
using System.Windows.Input;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Core.Serializers;
using ReactiveUI;

namespace Audora.ViewModels;

public class PlaylistEditorViewModel : ReactiveObject
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly IMessageSerializer<byte[]> _serializer;

    private PlaylistViewModel? _selectedPlaylist;
    
    public ObservableCollection<PlaylistViewModel> Playlists { get; } = [];

    public ReadOnlyObservableCollection<TrackViewModel>? PlaylistTracks => SelectedPlaylist?.Tracks;

    public PlaylistViewModel? SelectedPlaylist
    {
        get => _selectedPlaylist;
        set
        {
            _selectedPlaylist = value;
            this.RaisePropertyChanged(nameof(PlaylistTracks));
        }
    }

    public ICommand NewPlaylistCommand { get; }

    public ICommand CopyPlaylistCommand { get; }

    public ICommand DeletePlaylistCommand { get; }

    private readonly ICommand _deleteTrackCommand;
    
    public PlaylistEditorViewModel(
        IMemoryMessageBus messageBus,
        IMessageSerializer<byte[]> serializer)
    {
        _messageBus = messageBus;
        _serializer = serializer;

        NewPlaylistCommand = ReactiveCommand.Create(NewPlaylist);
        CopyPlaylistCommand = ReactiveCommand.Create(CopyPlaylist);
        DeletePlaylistCommand = ReactiveCommand.Create(RemovePlaylist);
        
        _deleteTrackCommand = ReactiveCommand.Create<TrackViewModel>(DeleteTrack);
        
        _messageBus.Subscribe<AlbumRemovedEvent>(PlaylistAlbumRemoved);
    }
    
    private void NewPlaylist()
    {
        var playlistVm = CreatePlaylist();
        
        SelectedPlaylist = playlistVm;
        this.RaisePropertyChanged(nameof(SelectedPlaylist));
        
        _messageBus.Publish(new AddPlaylistEvent(SelectedPlaylist.Playlist));
    }

    private void CopyPlaylist()
    {
        if (SelectedPlaylist == null)
        {
            return;
        }

        var playlist = _serializer.Clone(SelectedPlaylist.Playlist);
        playlist.Name = $"{SelectedPlaylist.Name} (copy)";
        
        var playlistVm = new PlaylistViewModel(_deleteTrackCommand, playlist);
        Playlists.Add(playlistVm);
        
        SelectedPlaylist = playlistVm;
        this.RaisePropertyChanged(nameof(SelectedPlaylist));
        
        _messageBus.Publish(new AddPlaylistEvent(SelectedPlaylist.Playlist));
    }

    private void RemovePlaylist()
    {
        if (SelectedPlaylist is null)
        {
            throw new Exception("[BUG] SelectedPlaylist is null");
        }
        
        // TODO are you sure dialog
        //_messageBus.Publish(new PlaylistAlbumRemovedEvent(SelectedPlaylist.Playlist.PlaylistAlbumId));
    }
    
    public void AddTrack(Track track, TrackViewModel? targetTrackVm = null)
    {
        bool newPlaylistCreated = false;
        
        if (SelectedPlaylist is null)
        {
            if (Playlists.Count == 0)
            {
                var playlistVm = CreatePlaylist();
                SelectedPlaylist = playlistVm;
                newPlaylistCreated = true;
            }
            else
            {
                return;
            }
        }
        
        SelectedPlaylist.AddTrack(track, targetTrackVm);

        if (newPlaylistCreated)
        {
            _messageBus.Publish(new AddPlaylistEvent(SelectedPlaylist.Playlist));
        }
        else
        {
            _messageBus.Publish(new UpdatePlaylistEvent(SelectedPlaylist.Playlist));
        }
    }

    private void DeleteTrack(TrackViewModel track)
    {
        if (SelectedPlaylist is null)
        {
            return;
        }
        
        SelectedPlaylist.DeleteTrack(track);
        
        _messageBus.Publish(new PlaylistAddedEvent(SelectedPlaylist.Playlist));
    }
    
    public void ReorderTrack(TrackViewModel track, TrackViewModel? targetTrack = null)
    {
        if (SelectedPlaylist is null)
        {
            throw new Exception("[BUG] SelectedPlaylist is null");
        }
        
        SelectedPlaylist.ReorderTrack(track, targetTrack);
        
        _messageBus.Publish(new PlaylistAddedEvent(SelectedPlaylist.Playlist));
    }
    
    private void PlaylistAlbumRemoved(AlbumRemovedEvent e)
    {
        //var playListToRemove = Playlists.Single(x => x.Playlist.PlaylistAlbumId == e.AlbumId);
        //Playlists.Remove(playListToRemove);
    }

    private PlaylistViewModel CreatePlaylist()
    {
        var playlistVm = new PlaylistViewModel(_deleteTrackCommand, new Playlist("New Playlist"));
        Playlists.Add(playlistVm);

        return playlistVm;
    }
}