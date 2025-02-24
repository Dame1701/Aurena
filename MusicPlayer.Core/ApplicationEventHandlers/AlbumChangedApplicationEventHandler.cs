using MusicPlayer.Core.ApplicationEvents;

namespace MusicPlayer.Core.ApplicationEventHandlers;

public class AlbumChangedApplicationEventHandler : ApplicationEventHandler<AlbumChangedEvent>
{
    public event EventHandler<AlbumChangedEvent>? AlbumChanged;
    
    public override void Handle(AlbumChangedEvent applicationEvent)
    {
        AlbumChanged?.Invoke(this, applicationEvent);
    }
}