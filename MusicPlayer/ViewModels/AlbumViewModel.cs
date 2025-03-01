using System.Windows.Input;
using MusicPlayer.Core.AppEvents;
using MusicPlayer.Core.MessageBus;
using MusicPlayer.Core.Models;
using MusicPlayer.Core.Services;
using ReactiveUI;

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
        _albumService.ChangeSelectedAlbum(Album);
    }

    private void GetArtwork()
    {
        _messageBus.Publish(new AlbumArtworkRequestEvent(Album));
    }
}