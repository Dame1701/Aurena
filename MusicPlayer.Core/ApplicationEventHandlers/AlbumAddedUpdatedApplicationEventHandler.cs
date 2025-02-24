using MusicPlayer.Core.ApplicationEvents;

namespace MusicPlayer.Core.ApplicationEventHandlers;

public class AlbumAddedUpdatedApplicationEventHandler : IApplicationEventHandler<AlbumAddedUpdatedEvent>
{
    public event EventHandler<AlbumAddedUpdatedEvent>? AlbumAddedUpdated;
    
    public void Handle(AlbumAddedUpdatedEvent albumAddedUpdatedEvent)
    {
        AlbumAddedUpdated?.Invoke(this, albumAddedUpdatedEvent);
    }
}