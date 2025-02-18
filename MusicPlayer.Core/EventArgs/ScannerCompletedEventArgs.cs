namespace MusicPlayer.Core.EventArgs;

public class ScannerCompletedEventArgs(List<string> errors) : System.EventArgs
{
    public List<string> Errors { get; private set; } = errors;
}