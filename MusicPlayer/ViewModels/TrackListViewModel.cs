using System.Collections.ObjectModel;
using MusicPlayer.Core.Models;
using MusicPlayer.Core.Repositories;

namespace MusicPlayer.ViewModels;

public class TrackListViewModel(IAlbumRepository albumRepository)
{
    public ObservableCollection<TrackListViewModel> Tracks { get; } = [];
    
    public Album SelectedAlbum { get; set; }
}