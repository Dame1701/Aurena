using MusicPlayer.Core.DomainEvents;

namespace MusicPlayer.Core.DomainEventHandlers.EventHandlers;

public abstract class DomainEventHandler<TDomainEvent> where TDomainEvent: DomainEvent
{
    public abstract void Handle(TDomainEvent domainEvent);
}