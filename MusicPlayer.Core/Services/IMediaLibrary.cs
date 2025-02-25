using MusicPlayer.Core.AppEvents;
using MusicPlayer.Core.EventArgs;

namespace MusicPlayer.Core.Services;

public interface IMediaLibrary : IDispatchAppEvent<AlbumsAddedUpdatedEvent>
{
    string DirectoryPath { get; set; }

    void GetAlbumsFromDb();

    void SearchAlbums(string searchTerms);
    
    void Scan();

    void Stop();
    
    event EventHandler<ScannerCompletedEventArgs>? Completed;

    event EventHandler<ScannerInfoEventArgs>? Info;

    event EventHandler<ScannerStateChangedEventArgs>? StateChanged;
}