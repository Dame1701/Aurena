using MusicPlayer.Core.ApplicationEvents;

namespace MusicPlayer.Core.ApplicationEventHandlers;

public abstract class ApplicationEventHandler<TEvent> where TEvent: ApplicationEvent
{
    public abstract void Handle(TEvent applicationEvent);
}