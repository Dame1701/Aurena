namespace MusicPlayer.Core.ApplicationEventHandlers;

public interface IApplicationEventHandler<in TEvent>
{
    public abstract void Handle(TEvent albumAddedUpdatedEvent);
}