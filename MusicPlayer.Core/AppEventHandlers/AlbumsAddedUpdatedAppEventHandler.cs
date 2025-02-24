using MusicPlayer.Core.AppEvents;

namespace MusicPlayer.Core.AppEventHandlers;

public class AlbumsAddedUpdatedAppEventHandler : IAppEventHandler<AlbumsAddedUpdatedEvent>
{
    public event EventHandler<AlbumsAddedUpdatedEvent>? AlbumsAddedUpdated;
    
    public void Handle(AlbumsAddedUpdatedEvent albumsAddedUpdatedEvent)
    {
        AlbumsAddedUpdated?.Invoke(this, albumsAddedUpdatedEvent);
    }
}