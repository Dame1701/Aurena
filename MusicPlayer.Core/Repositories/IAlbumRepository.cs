using MusicPlayer.Core.Models;

namespace MusicPlayer.Infrastructure;

public interface IAlbumRepository
{
    void AddAlbum(Album album);
    Album? GetAlbumById(Guid id);
    List<Album> GetAllAlbums();
    void UpdateAlbum(Album album);
    void DeleteAlbum(Guid id);
}