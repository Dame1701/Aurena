using MusicPlayer.Core.AppEventHandlers;
using MusicPlayer.Core.AppEvents;

namespace MusicPlayer.Core.AppEventDispatchers;

public class AppEventDispatcher<TEvent> : IRegisterAppEventHandler<TEvent> where TEvent : ApplicationEvent
{
    private readonly List<AppEventHandler<TEvent>> _eventHandlers = [];
    
    public void RegisterEventHandler(AppEventHandler<TEvent> appEventHandler)
    {
        if (_eventHandlers.Contains(appEventHandler))
        {
            throw new Exception("[Event handler already registered");
        }

        _eventHandlers.Add(appEventHandler);
    }

    public void UnregisterEventHandler(AppEventHandler<TEvent> appEventHandler)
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