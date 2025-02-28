using System.Windows.Input;
using MusicPlayer.Core.Models;
using MusicPlayer.Core.Services;
using ReactiveUI;

namespace MusicPlayer.ViewModels;

public class AlbumViewModel : ViewModelBase
{
    private readonly IAlbumService _albumService;
    
    public Album Album { get; }

    public ICommand AlbumSelectedCommand { get; }
    
    public ICommand GetArtworkCommand { get; }
    
    public AlbumViewModel(
        IAlbumService albumService,
        Album album)
    {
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
        _albumService.GetArtwork(Album);
    }
}