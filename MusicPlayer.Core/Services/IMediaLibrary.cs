using MusicPlayer.Core.AppEventHandlers;
using MusicPlayer.Core.AppEvents;
using MusicPlayer.Core.EventArgs;

namespace MusicPlayer.Core.Services;

public interface IMediaLibrary :
    IRegisterAppEventHandler<AlbumsAddedUpdatedEvent>,
    IRegisterAppEventHandler<MediaFileScannedEvent>
{
    string DirectoryPath { get; set; }

    void GetAlbumsFromDb();

    void SearchAlbums(string searchTerms);
    
    void Scan();

    void Stop();
}