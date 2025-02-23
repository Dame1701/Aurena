using DomainEventImplementation.DomainEvents;

namespace DomainEventImplementation.EventHandlers;

public class AlbumChangedEventHandler : DomainEventHandler<AlbumChangedEvent>
{
    public event EventHandler<AlbumChangedEvent>? AlbumChanged;
    
    public override void Handle(AlbumChangedEvent domainEvent)
    {
        AlbumChanged?.Invoke(this, domainEvent);
    }
}