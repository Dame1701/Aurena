using System.Collections.ObjectModel;
using System.Linq;
using DynamicData;
using MusicPlayer.Core.Models;

namespace MusicPlayer.ViewModels;

public class TrackListViewModel : ViewModelBase
{
    private AlbumTrackListSwitcherViewModel _parent;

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

    public TrackListViewModel(AlbumTrackListSwitcherViewModel parent)
    {
        _parent = parent;
    }
}