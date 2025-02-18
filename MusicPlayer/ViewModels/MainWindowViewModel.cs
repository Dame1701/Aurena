namespace MusicPlayer.ViewModels;

public class MainWindowViewModel(
    PlayerTransportViewModel playerTransportViewModel,
    AlbumListViewModel albumListViewModel) : ViewModelBase
{
    public PlayerTransportViewModel PlayerTransportViewModel { get; } = playerTransportViewModel;
    
    public AlbumListViewModel AlbumListViewModel { get; } = albumListViewModel;
}