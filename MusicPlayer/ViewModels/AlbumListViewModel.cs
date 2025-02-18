using System.Collections.ObjectModel;
using MusicPlayer.Core.Models;

namespace MusicPlayer.ViewModels;

public class AlbumListViewModel : ViewModelBase
{
    public ObservableCollection<Album> Albums { get; set; } = [
        new("Test1", "Damien", ""),
        new("Test2", "Damien", ""),
        new("Test3", "Damien", ""),
        new("Test4", "Damien", ""),
        new("Test5", "Damien", ""),
        new("Test6", "Damien", ""),
        new("Test7", "Damien", ""),
        new("Test8", "Damien", ""),
        new("Test9", "Damien", ""),
        new("Test10", "Damien", "")
    ];
}