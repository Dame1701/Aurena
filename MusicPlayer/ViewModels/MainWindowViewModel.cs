namespace MusicPlayer.ViewModels;

public class MainWindowViewModel(
    PlayerTransportViewModel playerTransportViewModel,
    AlbumTrackListSwitcherViewModel albumTrackListSwitcherViewModel) : ViewModelBase
{
    public PlayerTransportViewModel PlayerTransportViewModel { get; } = playerTransportViewModel;
    
    public AlbumTrackListSwitcherViewModel AlbumTrackListSwitcherViewModel { get; } = albumTrackListSwitcherViewModel;
}