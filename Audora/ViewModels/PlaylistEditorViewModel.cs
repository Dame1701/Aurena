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

public class PlaylistEditorViewModel
{
    private readonly IServiceProvider _serviceProvider;
    private readonly IMessageSerializer<byte[]> _serializer;
    
    public ObservableCollection<PlaylistViewModel> Playlists { get; } = [];
    
    public ObservableCollection<TrackViewModel> PlaylistTracks { get; } = [];

    public PlaylistViewModel? SelectedPlaylist { get; set; }
    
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