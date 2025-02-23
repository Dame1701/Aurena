using MusicPlayer.Core.Repositories;

namespace MusicPlayer.ViewModels;

public class AlbumTrackListSwitcherViewModel(IAlbumRepository albumRepository) : ViewModelBase
{
    public AlbumListViewModel AlbumListViewModel { get; set; } = new(albumRepository);

    public TrackListViewModel TrackListViewModel { get; set; } = new();

    public AlbumListViewType CurrentView { get; set; } = AlbumListViewType.AlbumListView;
}