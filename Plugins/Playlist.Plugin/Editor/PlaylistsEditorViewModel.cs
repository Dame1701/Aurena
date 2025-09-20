// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Windows.Input;
using Audora.Core.Events;
using Audora.Core.MediaLibrary;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Core.Serializers;
using Audora.UI.Common;
using Audora.UI.Editors;
using Avalonia.Threading;
using DynamicData;
using Material.Icons;
using ReactiveUI;

namespace Playlist.Plugin.Editor;

public class PlaylistsEditorViewModel : EditorViewModel
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly IMessageSerializer<byte[]> _serializer;

    private PlaylistTracksEditorViewModel? _selectedPlaylist;
    
    public override MaterialIconKind Icon => MaterialIconKind.PlaylistEdit;
    
    public override string FriendlyName => "Playlists";
    
    public override string EditorName =>  "Playlists";
    
    public ObservableCollection<PlaylistTracksEditorViewModel> Playlists { get; } = [];
    
    public PlaylistTracksEditorViewModel? SelectedPlaylist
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
    
    public PlaylistsEditorViewModel(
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
        var playlist = new Audora.Core.Models.Playlist("New Playlist");
        _messageBus.Publish(new AddPlaylistEvent(playlist));
    }
    
    private void CopyPlaylist()
    {
        if (SelectedPlaylist == null)
        {
            return;
        }

        // TODO no good this will replicate the IDs we need new ids
        var copiedPlaylist = SelectedPlaylist.Clone(_serializer);
        copiedPlaylist.Name = $"{SelectedPlaylist.Name} (copy)";
        
        _messageBus.Publish(new AddPlaylistEvent(copiedPlaylist));
    }
    
    private void PlaylistsAdded(PlaylistsAddedEvent e)
    {
        Dispatcher.UIThread.InvokeAsync(() =>
        {
            Playlists.AddRange(e.Playlists
                .Where(x => Playlists.All(p => p.Id != x.Id))
                .Select(x => new PlaylistTracksEditorViewModel(x)));
        });
    }
    
    private void PlaylistAdded(PlaylistAddedEvent e)
    {
        var playlistVm = new PlaylistTracksEditorViewModel(e.Playlist);
        Playlists.Add(playlistVm);
        
        SelectedPlaylist = playlistVm;
        this.RaisePropertyChanged(nameof(SelectedPlaylist));
    }

    private void PlaylistUpdated(PlaylistUpdatedEvent e)
    {
        var playlistToUpdate = Playlists.FirstOrDefault(x => x.Id == e.Playlist.Id);
        playlistToUpdate?.Update(e.Playlist);

        if (SelectedPlaylist?.Id == playlistToUpdate?.Id)
        {
            //SelectedPlaylist?.UpdatePlaylist(e.Playlist);
        }
    }
    
    private void PlaylistRemoved(PlaylistRemovedEvent e)
    {
        var removedPlaylist = Playlists.SingleOrDefault(p => p.Id == e.Id);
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
        _messageBus.Publish(new RemovePlaylistEvent(SelectedPlaylist.Id));
    }
    
    public void AddTrack(Track track, TrackViewModel? targetTrackVm = null)
    {
        /*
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
        */
    }

    private void DeleteTrack(TrackViewModel track)
    {
        if (SelectedPlaylist is null)
        {
            return;
        }
        
        //var updatedPlaylist = SelectedPlaylist.Playlist;
        //updatedPlaylist.OrderedTracks.Remove(track.Track);
    }
    
    public void ReorderTrack(TrackViewModel track, TrackViewModel? targetTrack = null)
    {
        if (SelectedPlaylist is null)
        {
            throw new Exception("[BUG] SelectedPlaylist is null");
        }
        
        //_messageBus.Publish(new PlaylistUpdatedEvent(SelectedPlaylist.Playlist));
    }
}