using System.Windows.Input;
using MusicPlayer.Core.Models;
using ReactiveUI;

namespace MusicPlayer.ViewModels;

public class AlbumViewModel : ViewModelBase
{
    private readonly AlbumListViewModel _albumListViewModel;
    
    public Album Album { get; }

    public ICommand AlbumSelectedCommand { get; }
    
    public AlbumViewModel(AlbumListViewModel albumListViewModel, Album album)
    {
        _albumListViewModel = albumListViewModel;
        Album = album;
        AlbumSelectedCommand = ReactiveCommand.Create(AlbumSelected);
    }
    
    private void AlbumSelected()
    {
        _albumListViewModel.SelectedAlbum = Album;
    }
}