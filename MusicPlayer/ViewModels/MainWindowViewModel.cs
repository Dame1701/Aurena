namespace MusicPlayer.ViewModels;

public class MainWindowViewModel : ViewModelBase
{
    public MainWindowViewModel()
    {
        PlayerTransportViewModel = new PlayerTransportViewModel();
    }
    
    public string Greeting { get; } = "Welcome to Avalonia!";
    
    public PlayerTransportViewModel PlayerTransportViewModel { get; }
}