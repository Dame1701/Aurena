// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.ObjectModel;
using System.Linq;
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

    private ICommand _deleteTrackCommand;
    
    //DeleteTrackCommand = ReactiveCommand.Create<TrackViewModel>(DeleteTrack);
    
    public PlaylistEditorViewModel(
        IMemoryMessageBus messageBus,
        IMessageSerializer<byte[]> serializer)
    {
        _messageBus = messageBus;
        _serializer = serializer;

        NewPlaylistCommand = ReactiveCommand.Create(NewPlaylist);
        CopyPlaylistCommand = ReactiveCommand.Create(CopyPlaylist);
        DeletePlaylistCommand = ReactiveCommand.Create(RemovePlaylist);
        
        _deleteTrackCommand = ReactiveCommand.Create<TrackViewModel>(DeleteFromPlaylist);
        
        _messageBus.Subscribe<AlbumRemovedEvent>(PlaylistAlbumRemoved);
    }
    
    public void AddTrackToPlaylist(Track track, TrackViewModel? targetTrackVm = null)
    {
        if (SelectedPlaylist is null)
        {
            if (Playlists.Count == 0)
            {
                NewPlaylist();
                SelectedPlaylist = Playlists[0];
            }
            else
            {
                return;
            }
        }
        
        SelectedPlaylist.AddTrack(track, targetTrackVm);
        
        _messageBus.Publish(new PlaylistAlbumAddedUpdatedEvent(SelectedPlaylist.Playlist));
    }

    private void DeleteFromPlaylist(TrackViewModel track)
    {
        if (SelectedPlaylist is null)
        {
            return;
        }
        
        SelectedPlaylist.DeleteTrack(track);
        
        _messageBus.Publish(new PlaylistAlbumAddedUpdatedEvent(SelectedPlaylist.Playlist));
    }
    
    public void ReorderTrack(TrackViewModel track, TrackViewModel? targetTrack = null)
    {
        if (SelectedPlaylist is null)
        {
            throw new Exception("[BUG] SelectedPlaylist is null");
        }
        
        SelectedPlaylist.ReorderTrack(track, targetTrack);
        
        _messageBus.Publish(new PlaylistAlbumAddedUpdatedEvent(SelectedPlaylist.Playlist));
    }
    
    private void NewPlaylist()
    {
        var playlistVm = new PlaylistViewModel(_deleteTrackCommand, new Playlist("New Playlist"));
        Playlists.Add(playlistVm);
        
        SelectedPlaylist = playlistVm;
        this.RaisePropertyChanged(nameof(SelectedPlaylist));

        _messageBus.Publish(new PlaylistAlbumAddedUpdatedEvent(SelectedPlaylist.Playlist));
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
        
        _messageBus.Publish(new PlaylistAlbumAddedUpdatedEvent(SelectedPlaylist.Playlist));
    }

    private void RemovePlaylist()
    {
        if (SelectedPlaylist is null)
        {
            throw new Exception("[BUG] SelectedPlaylist is null");
        }
        
        // TODO are you sure dialog
        _messageBus.Publish(new PlaylistAlbumRemovedEvent(SelectedPlaylist.Playlist.PlaylistAlbumId));
    }

    private void PlaylistAlbumRemoved(AlbumRemovedEvent e)
    {
        var playListToRemove = Playlists.Single(x => x.Playlist.PlaylistAlbumId == e.AlbumId);
        Playlists.Remove(playListToRemove);
    }
}