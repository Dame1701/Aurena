// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using MusicPlayer.Core.Events;
using MusicPlayer.Core.MessageBus;
using MusicPlayer.Events;
using MusicPlayer.Models;
using MusicPlayer.Services;
using ReactiveUI;
using Album = MusicPlayer.Core.Models.Album;

namespace MusicPlayer.ViewModels;

public class AlbumViewModel : ReactiveObject
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly IAlbumService _albumService;
    
    public required Album Album { get; set; }

    public string? ArtworkPath => Album.ArtworkPath;
    
    public ICommand AlbumSelectedCommand { get; }
    
    public ICommand GetArtworkCommand { get; }
    
    public AlbumViewModel(
        IMemoryMessageBus messageBus,
        IAlbumService albumService)
    {
        _messageBus = messageBus;
        _albumService = albumService;
        
        AlbumSelectedCommand = ReactiveCommand.Create(AlbumSelected);
        GetArtworkCommand = ReactiveCommand.Create(GetArtwork);
    }

    public void ArtworkUpdated()
    {
        this.RaisePropertyChanged(nameof(ArtworkPath));
    }
    
    private void AlbumSelected()
    {
        _albumService.ChangeSelectedAlbum(this);
        _messageBus.Publish(new AlbumViewChangedEvent(AlbumTrackListView.Track));
    }

    private void GetArtwork()
    {
        _messageBus.Publish(new AlbumArtworkRequestEvent(Album));
    }
}