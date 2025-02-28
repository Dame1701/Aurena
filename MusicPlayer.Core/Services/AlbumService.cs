using MusicPlayer.Core.AppEvents;
using MusicPlayer.Core.MessageBus;
using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.Services;

public interface IAlbumService
{
    public Album? SelectedAlbum { get; }
    
    public void ChangeSelectedAlbum(Album? newAlbum);
    
    public void GetArtwork(Album album);
}

internal class AlbumService(
    IMemoryMessageBus messageBus) : IAlbumService
{
    public Album? SelectedAlbum { get; private set; }

    public void ChangeSelectedAlbum(Album? newAlbum)
    {
        SelectedAlbum = newAlbum;
        messageBus.Publish(new AlbumChangedEvent(newAlbum));
    }

    public void GetArtwork(Album album)
    {
        messageBus.Publish(new AlbumArtworkRequestEvent(album));
    }
}