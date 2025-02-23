using MusicPlayer.Core.DomainEventHandlers.EventHandlers;
using MusicPlayer.Core.DomainEvents;

namespace MusicPlayer.Core.DomainEventDispatchers;

public class EventDispatcher<TDomainEvent> where TDomainEvent : DomainEvent
{
    private readonly List<DomainEventHandler<TDomainEvent>> _eventHandlers = [];

    public void RegisterEventHandler(DomainEventHandler<TDomainEvent> eventHandler)
    {
        if (_eventHandlers.Contains(eventHandler))
        {
            throw new Exception("[Event handler already registered");
        }

        _eventHandlers.Add(eventHandler);
    }

    public void UnregisterEventHandler(DomainEventHandler<TDomainEvent> eventHandler)
    {
        if (!_eventHandlers.Contains(eventHandler))
        {
            throw new Exception("Event handler not registered");
        }
    }

    public void Publish(TDomainEvent domainEvent)
    {
        if (_eventHandlers.Count == 0)
        {
            return;
        }

        foreach (var eventHandler in _eventHandlers)
        {
            eventHandler.Handle(domainEvent);
        }
    }
}