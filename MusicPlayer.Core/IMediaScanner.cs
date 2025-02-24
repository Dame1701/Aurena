using MusicPlayer.Core.AppEvents;
using MusicPlayer.Core.EventArgs;

namespace MusicPlayer.Core;

public interface IMediaScanner : IDispatchApplicationEvent<AlbumsAddedUpdatedEvent>
{
    public string DirectoryPath { get; set; }

    public void GetAlbumsFromDb();
    
    public void Scan();

    public void Stop();
    
    public event EventHandler<ScannerCompletedEventArgs>? Completed;

    public event EventHandler<ScannerInfoEventArgs>? Info;

    public event EventHandler<ScannerStateChangedEventArgs>? StateChanged;
}