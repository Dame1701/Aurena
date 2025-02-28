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
    
    public Album Album { get; }

    public ICommand AlbumSelectedCommand { get; }
    
    public ICommand GetArtworkCommand { get; }
    
    public AlbumViewModel(
        IMemoryMessageBus messageBus,
        IAlbumService albumService,
        Album album)
    {
        _messageBus = messageBus;
        _messageBus.Subscribe<AlbumArtworkUpdatedEvent>(AlbumArtworkUpdated);
        
        _albumService = albumService;
        
        Album = album;
        AlbumSelectedCommand = ReactiveCommand.Create(AlbumSelected);
        GetArtworkCommand = ReactiveCommand.Create(GetArtwork);
    }
    
    private void AlbumSelected()
    {
        _albumService.ChangeSelectedAlbum(Album);
    }

    private void GetArtwork()
    {
        _messageBus.Publish(new AlbumArtworkRequestEvent(Album));
    }

    private void AlbumArtworkUpdated(AlbumArtworkUpdatedEvent e)
    {
        if (e.Album.Id == Album.Id)
        {
            this.RaisePropertyChanged(nameof(Core.Models.Album.ArtworkPath));
        }
    }
}