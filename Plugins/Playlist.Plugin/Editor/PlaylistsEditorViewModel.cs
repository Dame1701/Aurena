// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Windows.Input;
using Audora.Core.Events;
using Audora.Core.MediaLibrary;
using Audora.Core.MessageBus;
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

    private PlaylistTracksViewModel? _selectedPlaylist;
    
    public override MaterialIconKind Icon => MaterialIconKind.PlaylistEdit;
    
    public override string FriendlyName => "Playlists";
    
    public override string EditorName =>  "Playlists";
    
    public ObservableCollection<PlaylistTracksViewModel> Playlists { get; } = [];
    
    public PlaylistTracksViewModel? SelectedPlaylist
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
    }
    
    private void RemovePlaylist()
    {
        if (SelectedPlaylist is null)
        {
            return;
        }
        
        // TODO are you sure dialog
       // _messageBus.Publish(new RemovePlaylistEvent(SelectedPlaylist.Id));
    }
    
    private void PlaylistsAdded(PlaylistsAddedEvent e)
    {
        Dispatcher.UIThread.InvokeAsync(() =>
        {
            Playlists.AddRange(e.Playlists.Select(x => new PlaylistTracksViewModel(x)));
        });
    }
    
    private void PlaylistAdded(PlaylistAddedEvent e)
    {
        var playlistVm = new PlaylistTracksViewModel(e.Playlist);
        Playlists.Add(playlistVm);
        
        SelectedPlaylist = playlistVm;
        this.RaisePropertyChanged(nameof(SelectedPlaylist));
    }

    private void PlaylistUpdated(PlaylistUpdatedEvent e)
    {
       
    }
    
    private void PlaylistRemoved(PlaylistRemovedEvent e)
    {
    }

    private void DeleteTrack(TrackViewModel track)
    {
        if (SelectedPlaylist is null)
        {
            return;
        }
    }
    
    public void ReorderTrack(TrackViewModel track, TrackViewModel? targetTrack = null)
    {
        if (SelectedPlaylist is null)
        {
            throw new Exception("[BUG] SelectedPlaylist is null");
        }
    }
}