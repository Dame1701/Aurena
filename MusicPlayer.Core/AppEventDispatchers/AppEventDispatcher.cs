using MusicPlayer.Core.AppEventHandlers;
using MusicPlayer.Core.AppEvents;

namespace MusicPlayer.Core.AppEventDispatchers;

public class AppEventDispatcher<TEvent> : IDispatchApplicationEvent<TEvent> where TEvent : ApplicationEvent
{
    private readonly List<IAppEventHandler<TEvent>> _eventHandlers = [];
    
    public void RegisterEventHandler(IAppEventHandler<TEvent> appEventHandler)
    {
        if (_eventHandlers.Contains(appEventHandler))
        {
            throw new Exception("[Event handler already registered");
        }

        _eventHandlers.Add(appEventHandler);
    }

    public void UnregisterEventHandler(IAppEventHandler<TEvent> appEventHandler)
    {
        if (!_eventHandlers.Contains(appEventHandler))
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