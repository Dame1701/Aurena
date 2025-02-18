using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.Repositories;

public interface IAlbumRepository
{
    void AddOrUpdateAlbum(Album album);
    Album? GetAlbumById(Guid id);
    List<Album> GetAllAlbums();
    Album? FindAlbumByName(string name);
    void DeleteAlbum(Guid id);
}