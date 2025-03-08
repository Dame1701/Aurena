// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Windows.Input;
using Audora.Core.Models;
using Audora.Core.Serializers;
using ReactiveUI;

namespace Audora.ViewModels;

public class PlaylistEditorViewModel : ReactiveObject
{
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

    public PlaylistEditorViewModel(IMessageSerializer<byte[]> serializer)
    {
        _serializer = serializer;

        NewPlaylistCommand = ReactiveCommand.Create(NewPlaylist);
        CopyPlaylistCommand = ReactiveCommand.Create(CopyPlaylist);
        DeletePlaylistCommand = ReactiveCommand.Create(DeletePlaylist);
    }

    public void AddTrackToPlaylist(Track track)
    {
        SelectedPlaylist?.AddTrack(track);
    }

    public void ReorderTrack(TrackViewModel track, TrackViewModel targetTrack)
    {
        if (PlaylistTracks is null)
        {
            return;
        }

        var oldIndex = PlaylistTracks.IndexOf(track);
        var newIndex = PlaylistTracks.IndexOf(targetTrack);

        if (oldIndex != -1 && newIndex != -1 && oldIndex != newIndex)
        {
            //PlaylistTracks.Move(oldIndex, newIndex);
        }
    }
    
    private void NewPlaylist()
    {
        var playlist = new PlaylistViewModel(new Playlist("New Playlist"));
        Playlists.Add(playlist);
        
        SelectedPlaylist = playlist;
        this.RaisePropertyChanged(nameof(SelectedPlaylist));
    }

    private void CopyPlaylist()
    {
        if (SelectedPlaylist == null)
        {
            return;
        }

        var playlist = _serializer.Clone(SelectedPlaylist.Playlist);
        playlist.Name = $"{SelectedPlaylist.Name} (copy)";
        Playlists.Add(new PlaylistViewModel(playlist));
    }

    private void DeletePlaylist()
    {
        // TODO are you sure dialog
        if (SelectedPlaylist != null)
        {
            Playlists.Remove(SelectedPlaylist);
        }
    }
}