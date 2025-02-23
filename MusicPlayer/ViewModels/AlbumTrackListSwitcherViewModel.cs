using MusicPlayer.Core.Repositories;
using MusicPlayer.Views;

namespace MusicPlayer.ViewModels;

public class AlbumTrackListSwitcherViewModel : ViewModelBase
{
    private AlbumViewModel? _selectedAlbum;
    
    public AlbumTrackListSwitcherViewModel(
        IAlbumRepository albumRepository,
        PlayerTransportViewModel playerTransportViewModel)
    {
        AlbumListViewModel = new AlbumListViewModel(this, albumRepository);
        TrackListViewModel = new TrackListViewModel(this, playerTransportViewModel);
    }
    
    public AlbumListViewModel AlbumListViewModel { get; set; }

    public TrackListViewModel TrackListViewModel { get; set; }

    public AlbumViewModel? SelectedAlbum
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