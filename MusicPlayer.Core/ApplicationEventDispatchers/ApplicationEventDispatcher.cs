using MusicPlayer.Core.ApplicationEventHandlers;
using MusicPlayer.Core.ApplicationEvents;

namespace MusicPlayer.Core.ApplicationEventDispatchers;

public class ApplicationEventDispatcher<TEvent> : IDispatchApplicationEvent<TEvent> where TEvent : ApplicationEvent
{
    private readonly List<IApplicationEventHandler<TEvent>> _eventHandlers = [];
    
    public void RegisterEventHandler(IApplicationEventHandler<TEvent> applicationEventHandler)
    {
        if (_eventHandlers.Contains(applicationEventHandler))
        {
            throw new Exception("[Event handler already registered");
        }

        _eventHandlers.Add(applicationEventHandler);
    }

    public void UnregisterEventHandler(IApplicationEventHandler<TEvent> applicationEventHandler)
    {
        if (!_eventHandlers.Contains(applicationEventHandler))
        {
            throw new Exception("Event handler not registered");
        }
    }

    public void Publish(TEvent domainEvent)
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