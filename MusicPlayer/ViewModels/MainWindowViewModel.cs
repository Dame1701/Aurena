namespace MusicPlayer.ViewModels;

public class MainWindowViewModel(PlayerTransportViewModel playerTransportViewModel) : ViewModelBase
{
    public string Greeting { get; } = "Welcome to Avalonia!";
    
    public PlayerTransportViewModel PlayerTransportViewModel { get; } = playerTransportViewModel;
}