namespace MusicPlayer.Core.EventArgs;

public class ScannerStateChangedEventArgs(ScannerState state) : System.EventArgs
{
    public ScannerState State { get; private set; } = state;
}