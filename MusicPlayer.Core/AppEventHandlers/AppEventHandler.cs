namespace MusicPlayer.Core.AppEventHandlers;

public abstract class AppEventHandler<TEvent> 
{
    public event EventHandler<TEvent>? EventRaised;
    
    public void Handle(TEvent appEvent)
    {
        EventRaised?.Invoke(this, appEvent);
    }
}