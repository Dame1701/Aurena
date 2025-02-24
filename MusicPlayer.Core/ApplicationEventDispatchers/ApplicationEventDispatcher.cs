using MusicPlayer.Core.ApplicationEventHandlers;
using MusicPlayer.Core.ApplicationEvents;

namespace MusicPlayer.Core.ApplicationEventDispatchers;

public class ApplicationEventDispatcher<TDomainEvent> where TDomainEvent : ApplicationEvent
{
    private readonly List<ApplicationEventHandler<TDomainEvent>> _eventHandlers = [];

    public void RegisterEventHandler(ApplicationEventHandler<TDomainEvent> applicationEventHandler)
    {
        if (_eventHandlers.Contains(applicationEventHandler))
        {
            throw new Exception("[Event handler already registered");
        }

        _eventHandlers.Add(applicationEventHandler);
    }

    public void UnregisterEventHandler(ApplicationEventHandler<TDomainEvent> applicationEventHandler)
    {
        if (!_eventHandlers.Contains(applicationEventHandler))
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