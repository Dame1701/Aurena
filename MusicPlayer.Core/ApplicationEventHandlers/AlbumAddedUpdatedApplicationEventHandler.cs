using MusicPlayer.Core.ApplicationEvents;

namespace MusicPlayer.Core.ApplicationEventHandlers;

public class AlbumAddedUpdatedApplicationEventHandler : IApplicationEventHandler<AlbumAddedUpdatedEvent>
{
    public event EventHandler<AlbumAddedUpdatedEvent>? AlbumAdded;
    
    public void Handle(AlbumAddedUpdatedEvent applicationUpdatedEvent)
    {
        AlbumAdded?.Invoke(this, applicationUpdatedEvent);
    }
}