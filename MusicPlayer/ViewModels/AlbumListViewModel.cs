using System.Collections.ObjectModel;
using MusicPlayer.Core.Models;

namespace MusicPlayer.ViewModels;

public class AlbumListViewModel : ViewModelBase
{
    public ObservableCollection<Album> Albums { get; set; } = [
        new("Album", "Artist", ""),
        new("Album", "Artist", ""),
        new("Album", "Artist", ""),
        new("Album", "Artist", ""),
        new("Album", "Artist", ""),
        new("Album", "Artist", ""),
        new("Album", "Artist", ""),
        new("Album", "Artist", ""),
        new("Album", "Artist", ""),
        new("Album", "Artist", "")
    ];
}