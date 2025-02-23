using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using DynamicData;
using MusicPlayer.Core.Models;
using MusicPlayer.Core.Repositories;

namespace MusicPlayer.ViewModels;

public class TrackListViewModel : ViewModelBase
{ 
    public ObservableCollection<TrackViewModel> Tracks { get; } = [];

    public Album? SelectedAlbum
    {
        set
        {
            Tracks.Clear();

            if (value is null)
            {
                return;
            }
            
            Tracks.AddRange(value.Tracks
                .OrderBy(t => t.Index)
                .Select(t => new TrackViewModel(t)));
        }
    }

    public TrackListViewModel()
    {
    }
}