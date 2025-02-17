namespace MusicPlayer.ViewModels;

public class MainWindowViewModel : ViewModelBase
{
    public MainWindowViewModel(
        PlayerTransportViewModel playerTransportViewModel)
    {
        PlayerTransportViewModel = playerTransportViewModel;
    }
    
    public string Greeting { get; } = "Welcome to Avalonia!";
    
    public PlayerTransportViewModel PlayerTransportViewModel { get; }
}