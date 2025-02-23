using MusicPlayer.Core.DomainEvents;

namespace MusicPlayer.Core.DomainEventHandlers;

public abstract class DomainEventHandler<TDomainEvent> where TDomainEvent: DomainEvent
{
    public abstract void Handle(TDomainEvent domainEvent);
}