namespace MusicPlayer.Core;

public interface IMediaScanner
{
    public string DirectoryPath { get; set; }
    
    public void Scan();

    public void Stop();
    
    public event EventHandler? Completed;

    public event EventHandler? Info;

    public event EventHandler? StateChanged;
}