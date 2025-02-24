using MusicPlayer.Core.AppEvents;

namespace MusicPlayer.Core.AppEventHandlers;

public class AlbumChangedAppEventHandler : IAppEventHandler<AlbumChangedEvent>
{
    public event EventHandler<AlbumChangedEvent>? AlbumChanged;
    
    public void Handle(AlbumChangedEvent albumChangedEvent)
    {
        AlbumChanged?.Invoke(this, albumChangedEvent);
    }
}