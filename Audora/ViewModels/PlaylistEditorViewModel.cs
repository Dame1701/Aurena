// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.ObjectModel;
using System.Windows.Input;
using Audora.Core.Models;
using Audora.Core.Serializers;
using Microsoft.Extensions.DependencyInjection;
using ReactiveUI;

namespace Audora.ViewModels;

public class PlaylistEditorViewModel : ReactiveObject
{
    private readonly IServiceProvider _serviceProvider;
    private readonly IMessageSerializer<byte[]> _serializer;

    private PlaylistViewModel? _selectedPlaylist;
    
    public ObservableCollection<PlaylistViewModel> Playlists { get; } = [];

    public ObservableCollection<TrackViewModel> PlaylistTracks =>
        SelectedPlaylist is not null 
            ? SelectedPlaylist.Tracks 
            : [];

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

    public PlaylistEditorViewModel(IServiceProvider serviceProvider, IMessageSerializer<byte[]> serializer)
    {
        _serviceProvider = serviceProvider;
        _serializer = serializer;

        NewPlaylistCommand = ReactiveCommand.Create(NewPlaylist);
        CopyPlaylistCommand = ReactiveCommand.Create(CopyPlaylist);
        DeletePlaylistCommand = ReactiveCommand.Create(DeletePlaylist);
    }

    public void AddTrackToPlaylist(TrackViewModel track)
    {
        SelectedPlaylist?.Tracks.Add(track);
    }

    private void NewPlaylist()
    {
        var playlist = _serviceProvider.GetRequiredService<PlaylistViewModel>();
        playlist.Playlist = new Playlist("New Playlist");
        Playlists.Add(playlist);
    }

    private void CopyPlaylist()
    {
        if (SelectedPlaylist != null)
        {
            var playlist = _serviceProvider.GetRequiredService<PlaylistViewModel>();
            playlist.Playlist = _serializer.Clone(SelectedPlaylist.Playlist);
            playlist.Playlist.Name = $"{SelectedPlaylist.Name} (copy)";
            Playlists.Add(playlist);
        }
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