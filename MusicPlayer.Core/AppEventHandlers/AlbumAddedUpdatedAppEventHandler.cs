using MusicPlayer.Core.AppEvents;

namespace MusicPlayer.Core.AppEventHandlers;

public class AlbumAddedUpdatedAppEventHandler : IAppEventHandler<AlbumAddedUpdatedEvent>
{
    public event EventHandler<AlbumAddedUpdatedEvent>? AlbumAddedUpdated;
    
    public void Handle(AlbumAddedUpdatedEvent albumAddedUpdatedEvent)
    {
        AlbumAddedUpdated?.Invoke(this, albumAddedUpdatedEvent);
    }
}