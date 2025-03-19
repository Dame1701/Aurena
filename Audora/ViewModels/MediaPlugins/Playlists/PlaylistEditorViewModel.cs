// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using Audora.Core.Events;
using Audora.Core.MediaLibrary;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Core.Serializers;
using Avalonia.Threading;
using DynamicData;
using ReactiveUI;

namespace Audora.ViewModels;

public class PlaylistEditorViewModel : ReactiveObject
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly IMessageSerializer<byte[]> _serializer;

    private PlaylistViewModel? _selectedPlaylist;
    
    public ObservableCollection<PlaylistViewModel> Playlists { get; } = [];
    
    public PlaylistViewModel? SelectedPlaylist
    {
        get => _selectedPlaylist;
        set
        {
            _selectedPlaylist = value;
            this.RaisePropertyChanged();
        }
    }

    public ICommand NewPlaylistCommand { get; }

    public ICommand CopyPlaylistCommand { get; }

    public ICommand RemovePlaylistCommand { get; }

    private readonly ICommand _deleteTrackCommand;
    
    public PlaylistEditorViewModel(
        IMemoryMessageBus messageBus,
        IMessageSerializer<byte[]> serializer)
    {
        _messageBus = messageBus;
        _serializer = serializer;

        NewPlaylistCommand = ReactiveCommand.Create(NewPlaylist);
        CopyPlaylistCommand = ReactiveCommand.Create(CopyPlaylist);
        RemovePlaylistCommand = ReactiveCommand.Create(RemovePlaylist);
        
        _deleteTrackCommand = ReactiveCommand.Create<TrackViewModel>(DeleteTrack);
        
        _messageBus.Subscribe<PlaylistsAddedEvent>(PlaylistsAdded);
        _messageBus.Subscribe<PlaylistAddedEvent>(PlaylistAdded);
        _messageBus.Subscribe<PlaylistUpdatedEvent>(PlaylistUpdated);
        _messageBus.Subscribe<PlaylistRemovedEvent>(PlaylistRemoved);
    }
    
    public void GetPlaylistsFromDb()
    {
        _messageBus.Publish(new MediaLibraryRequestItemsEvent(MediaLibraryIds.PlaylistMediaLibraryId));
    }
    
    private void NewPlaylist()
    {
        var playlist = new Playlist("New Playlist");
        _messageBus.Publish(new AddPlaylistEvent(playlist));
    }
    
    private void CopyPlaylist()
    {
        if (SelectedPlaylist == null)
        {
            return;
        }

        // TODO no good this will replicate the IDs we need new ids
        var copiedPlaylist = _serializer.Clone(SelectedPlaylist.Playlist);
        copiedPlaylist.Name = $"{SelectedPlaylist.Name} (copy)";
        
        _messageBus.Publish(new AddPlaylistEvent(copiedPlaylist));
    }
    
    private void PlaylistsAdded(PlaylistsAddedEvent e)
    {
        Dispatcher.UIThread.InvokeAsync(() =>
        {
            Playlists.AddRange(e.Playlists
                .Where(a => Playlists.All(p => p.Playlist.Id != a.Id))
                .Select(a => new PlaylistViewModel(_messageBus, null, a)));
        });
    }
    
    private void PlaylistAdded(PlaylistAddedEvent e)
    {
        var playlistVm = new PlaylistViewModel(_messageBus, _deleteTrackCommand, e.Playlist);
        Playlists.Add(playlistVm);
        
        SelectedPlaylist = playlistVm;
        this.RaisePropertyChanged(nameof(SelectedPlaylist));
    }

    private void PlaylistUpdated(PlaylistUpdatedEvent e)
    {
        var playlistToUpdate = Playlists.FirstOrDefault(x => x.Playlist.Id == e.Playlist.Id);
        if (playlistToUpdate is not null)
        {
            playlistToUpdate.Playlist = e.Playlist;
        }

        if (SelectedPlaylist?.Playlist.Id == playlistToUpdate?.Playlist.Id)
        {
            SelectedPlaylist?.UpdatePlaylist(e.Playlist);
            //SelectedPlaylist?.Playlist.UpdateTracks(e.Playlist.Tracks);
            //this.RaisePropertyChanged(nameof(SelectedPlaylist));
            //this.RaisePropertyChanged(nameof(SelectedPlaylistTracks));
        }
    }
    
    private void PlaylistRemoved(PlaylistRemovedEvent e)
    {
        var removedPlaylist = Playlists.SingleOrDefault(p => p.Playlist.Id == e.Id);
        if (removedPlaylist is not null)
        {
            Playlists.Remove(removedPlaylist);
        }
    }
    
    private void RemovePlaylist()
    {
        if (SelectedPlaylist is null)
        {
            return;
        }
        
        // TODO are you sure dialog
        _messageBus.Publish(new RemovePlaylistEvent(SelectedPlaylist.Playlist.Id));
    }
    
    public void AddTrack(Track track, TrackViewModel? targetTrackVm = null)
    {
        Playlist playlist;
        var newPlaylistCreated = false;
        
        if (SelectedPlaylist is null)
        {
            if (Playlists.Count == 0)
            {
                playlist = new Playlist("New Playlist");
                newPlaylistCreated = true;
            }
            else
            {
                return;
            }
        }
        else
        {
            playlist = SelectedPlaylist.Playlist;
        }
        
        playlist.PlaylistTracks.Add(new PlaylistTrack(track));

        if (newPlaylistCreated)
        {
            _messageBus.Publish(new AddPlaylistEvent(playlist));
        }
        else
        {
            _messageBus.Publish(new UpdatePlaylistEvent(playlist));
        }
    }

    private void DeleteTrack(TrackViewModel track)
    {
        if (SelectedPlaylist is null)
        {
            return;
        }
        
        var updatedPlaylist = SelectedPlaylist.Playlist;
        updatedPlaylist.OrderedTracks.Remove(track.Track);

        //SelectedPlaylist.DeleteTrack(track);

        //_messageBus.Publish(new PlaylistUpdatedEvent(SelectedPlaylist.Playlist));
    }
    
    public void ReorderTrack(TrackViewModel track, TrackViewModel? targetTrack = null)
    {
        if (SelectedPlaylist is null)
        {
            throw new Exception("[BUG] SelectedPlaylist is null");
        }
        
        //SelectedPlaylist.ReorderTrack(track, targetTrack);
        
        _messageBus.Publish(new PlaylistUpdatedEvent(SelectedPlaylist.Playlist));
    }
}