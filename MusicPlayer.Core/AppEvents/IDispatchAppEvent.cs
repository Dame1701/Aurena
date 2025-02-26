using MusicPlayer.Core.AppEventHandlers;

namespace MusicPlayer.Core.AppEvents;

public interface IDispatchAppEvent<TEvent> where TEvent : ApplicationEvent
{
    public void RegisterEventHandler(AppEventHandler<TEvent> handler);
}