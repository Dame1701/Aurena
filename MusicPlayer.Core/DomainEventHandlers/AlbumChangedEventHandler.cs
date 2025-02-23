using MusicPlayer.Core.DomainEvents;

namespace MusicPlayer.Core.DomainEventHandlers;

public class AlbumChangedEventHandler : DomainEventHandler<AlbumChangedEvent>
{
    public event EventHandler<AlbumChangedEvent>? AlbumChanged;
    
    public override void Handle(AlbumChangedEvent domainEvent)
    {
        AlbumChanged?.Invoke(this, domainEvent);
    }
}