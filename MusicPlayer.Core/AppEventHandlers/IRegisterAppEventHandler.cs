namespace MusicPlayer.Core.AppEventHandlers;

public interface IRegisterAppEventHandler<TEvent>
{
    void RegisterEventHandler(AppEventHandler<TEvent> handler);
}