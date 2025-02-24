using MusicPlayer.Core.ApplicationEventDispatchers;
using MusicPlayer.Core.ApplicationEventHandlers;
using MusicPlayer.Core.ApplicationEvents;
using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.Services;

public interface IAlbumService
{
    public Album? SelectedAlbum { get; }

    public void RegisterEventHandler(AlbumChangedApplicationEventHandler handler);
    
    public void ChangeSelectedAlbum(Album? newAlbum);
}

internal class AlbumService : IAlbumService
{
    private readonly AlbumChangedApplicationEventDispatcher _albumChangedApplicationEventDispatcher;

    public AlbumService()
    {
        _albumChangedApplicationEventDispatcher = new AlbumChangedApplicationEventDispatcher();
    }

    public void RegisterEventHandler(AlbumChangedApplicationEventHandler handler)
    {
        _albumChangedApplicationEventDispatcher.RegisterEventHandler(handler);
    }
    
    public Album? SelectedAlbum { get; private set; }
    
    public void ChangeSelectedAlbum(Album? newAlbum)
    {
        SelectedAlbum = newAlbum;
        _albumChangedApplicationEventDispatcher.Publish(new AlbumChangedEvent(newAlbum));
    }
}