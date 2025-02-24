namespace MusicPlayer.Core.AppEventHandlers;

public interface IAppEventHandler<in TEvent>
{
    public void Handle(TEvent appEvent);
}