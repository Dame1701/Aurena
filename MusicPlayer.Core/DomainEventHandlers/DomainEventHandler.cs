using DomainEventImplementation.DomainEvents;

namespace DomainEventImplementation.EventHandlers;

public abstract class DomainEventHandler<TDomainEvent> where TDomainEvent: DomainEvent
{
    public abstract void Handle(TDomainEvent domainEvent);
}