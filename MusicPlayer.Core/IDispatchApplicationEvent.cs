using MusicPlayer.Core.ApplicationEventHandlers;
using MusicPlayer.Core.ApplicationEvents;

namespace MusicPlayer.Core;

public interface IDispatchApplicationEvent<out TEvent> where TEvent : ApplicationEvent
{
    public void RegisterEventHandler(IApplicationEventHandler<TEvent> handler);
}