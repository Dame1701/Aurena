using MusicPlayer.Core.AppEventHandlers;
using MusicPlayer.Core.AppEvents;

namespace MusicPlayer.Core;

public interface IDispatchApplicationEvent<out TEvent> where TEvent : ApplicationEvent
{
    public void RegisterEventHandler(IAppEventHandler<TEvent> handler);
}