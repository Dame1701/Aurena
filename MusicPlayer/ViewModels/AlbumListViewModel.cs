using System.Collections.ObjectModel;
using MusicPlayer.Core.Models;

namespace MusicPlayer.ViewModels;

public class AlbumListViewModel : ViewModelBase
{
    public AlbumListViewModel()
    {
        for (var x = 0; x < 300; x++)
        {
            Albums.Add(new AlbumViewModel
            {
                Album = new Album("Album1", "Artist", "")
            });
        }
    }
    
    public ObservableCollection<AlbumViewModel> Albums { get; } = [];
}