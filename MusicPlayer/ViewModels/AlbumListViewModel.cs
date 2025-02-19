using System.Collections.ObjectModel;
using DynamicData;
using MusicPlayer.Core.Models;

namespace MusicPlayer.ViewModels;

public class AlbumListViewModel : ViewModelBase
{
    public ObservableCollection<Album> Albums { get; set; } = [];

    public AlbumListViewModel()
    {
        for (var i = 0; i < 300; i++)
        {
            Albums.Add( new Album("Album", "Artist", ""));
        }
    }
}