using MusicPlayer.Core.Repositories;
using MusicPlayer.Views;

namespace MusicPlayer.ViewModels;

public class AlbumTrackListSwitcherViewModel : ViewModelBase
{
    private MusicPlayer.Core.Models.Album? _selectedAlbum;
    
    public AlbumTrackListSwitcherViewModel(IAlbumRepository albumRepository)
    {
        AlbumListViewModel = new AlbumListViewModel(this, albumRepository);
        TrackListViewModel = new TrackListViewModel(this);
    }
    
    public AlbumListViewModel AlbumListViewModel { get; set; }

    public TrackListViewModel TrackListViewModel { get; set; }

    public MusicPlayer.Core.Models.Album? SelectedAlbum
    {
        get => _selectedAlbum;
        set
        {
            _selectedAlbum = value;

            if (_selectedAlbum is not null)
            {
                TrackListViewModel.SelectedAlbum = _selectedAlbum;
                CurrentView = AlbumListViewType.TrackListView;
            }
            else
            {
                TrackListViewModel.SelectedAlbum = null;
                CurrentView = AlbumListViewType.AlbumListView;
            }
            
            OnPropertyChanged(nameof(CurrentView));
        }
    }
    
    public AlbumListViewType CurrentView { get; set; } = AlbumListViewType.AlbumListView;
}