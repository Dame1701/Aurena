using MusicPlayer.Core.ApplicationEvents;

namespace MusicPlayer.Core.ApplicationEventHandlers;

public class AlbumChangedApplicationEventHandler : IApplicationEventHandler<AlbumChangedEvent>
{
    public event EventHandler<AlbumChangedEvent>? AlbumChanged;
    
    public void Handle(AlbumChangedEvent albumChangedEvent)
    {
        AlbumChanged?.Invoke(this, albumChangedEvent);
    }
}