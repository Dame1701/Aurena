using MusicPlayer.Core.DomainEventDispatchers;
using MusicPlayer.Core.DomainEventHandlers.EventHandlers;
using MusicPlayer.Core.DomainEvents;
using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.Services;

public interface IAlbumService
{
    public Album? SelectedAlbum { get; }

    public void RegisterEventHandler(AlbumChangedEventHandler handler);
    
    public void ChangeSelectedAlbum(Album? newAlbum);
}

internal class AlbumService : IAlbumService
{
    private readonly AlbumChangedEventDispatcher _albumChangedEventDispatcher;

    public AlbumService()
    {
        _albumChangedEventDispatcher = new AlbumChangedEventDispatcher();
    }

    public void RegisterEventHandler(AlbumChangedEventHandler handler)
    {
        _albumChangedEventDispatcher.RegisterEventHandler(handler);
    }
    
    public Album? SelectedAlbum { get; private set; }
    
    public void ChangeSelectedAlbum(Album? newAlbum)
    {
        SelectedAlbum = newAlbum;
        _albumChangedEventDispatcher.Publish(new AlbumChangedEvent(newAlbum));
    }
}