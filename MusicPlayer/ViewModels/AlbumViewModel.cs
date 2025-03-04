// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using MusicPlayer.Core.Events;
using MusicPlayer.Core.MessageBus;
using MusicPlayer.Services;
using ReactiveUI;
using Album = MusicPlayer.Core.Models.Album;

namespace MusicPlayer.ViewModels;

public class AlbumViewModel : ReactiveObject
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly IAlbumPlayService _albumPlayService;
    
    public required Album Album { get; set; }

    public string? ArtworkPath => Album.ArtworkPath;
    
    public ICommand AlbumSelectedCommand { get; }
    
    public ICommand GetArtworkCommand { get; }
    
    public AlbumViewModel(
        IMemoryMessageBus messageBus,
        IAlbumPlayService albumPlayService)
    {
        _messageBus = messageBus;
        _albumPlayService = albumPlayService;
        
        AlbumSelectedCommand = ReactiveCommand.Create(AlbumSelected);
        GetArtworkCommand = ReactiveCommand.Create(GetArtwork);
    }

    public void ArtworkUpdated()
    {
        this.RaisePropertyChanged(nameof(ArtworkPath));
    }
    
    private void AlbumSelected()
    {
        _albumPlayService.ChangeSelectedAlbum(Album.Id);
        _messageBus.Publish(new AlbumViewChangedEvent(AlbumTrackListView.Track));
    }

    private void GetArtwork()
    {
        _messageBus.Publish(new AlbumArtworkRequestEvent(Album));
    }
}