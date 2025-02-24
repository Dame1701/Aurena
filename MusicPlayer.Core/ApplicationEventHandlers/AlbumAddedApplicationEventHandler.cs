using MusicPlayer.Core.ApplicationEvents;

namespace MusicPlayer.Core.ApplicationEventHandlers;

public class AlbumAddedApplicationEventHandler : IApplicationEventHandler<AlbumAddedEvent>
{
    public event EventHandler<AlbumAddedEvent>? AlbumAdded;
    
    public void Handle(AlbumAddedEvent applicationEvent)
    {
        AlbumAdded?.Invoke(this, applicationEvent);
    }
}