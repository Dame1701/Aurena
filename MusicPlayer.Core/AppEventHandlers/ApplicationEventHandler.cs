namespace MusicPlayer.Core.AppEventHandlers;

public interface IAppEventHandler<in TEvent>
{
    public abstract void Handle(TEvent appEvent);
}