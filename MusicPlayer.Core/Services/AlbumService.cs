using MusicPlayer.Core.AppEventDispatchers;
using MusicPlayer.Core.AppEventHandlers;
using MusicPlayer.Core.AppEvents;
using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.Services;

public interface IAlbumService : IDispatchApplicationEvent<AlbumChangedEvent>
{
    public Album? SelectedAlbum { get; }
    
    public void ChangeSelectedAlbum(Album? newAlbum);
}

internal class AlbumService : IAlbumService
{
    private readonly AlbumChangedAppEventDispatcher _albumChangedAppEventDispatcher = new();

    public void RegisterEventHandler(IAppEventHandler<AlbumChangedEvent> handler)
    {
        _albumChangedAppEventDispatcher.RegisterEventHandler(handler);
    }
    
    public Album? SelectedAlbum { get; private set; }

    public void ChangeSelectedAlbum(Album? newAlbum)
    {
        SelectedAlbum = newAlbum;
        _albumChangedAppEventDispatcher.Publish(new AlbumChangedEvent(newAlbum));
    }
}