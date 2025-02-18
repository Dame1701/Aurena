namespace MusicPlayer.Core.EventArgs;

public class ScannerInfoEventArgs(string info) : System.EventArgs
{
    public string Info { get; private set; } = info;
}