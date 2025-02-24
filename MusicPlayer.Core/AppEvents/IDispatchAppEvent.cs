using MusicPlayer.Core.AppEventHandlers;

namespace MusicPlayer.Core.AppEvents;

public interface IDispatchAppEvent<out TEvent> where TEvent : ApplicationEvent
{
    public void RegisterEventHandler(IAppEventHandler<TEvent> handler);
}