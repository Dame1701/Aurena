using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.Repositories;

public interface IAlbumRepository
{
    Task AddOrUpdateAlbumAsync(Album album);
    Task<Album?> GetAlbumByIdAsync(Guid id);
    Task<List<Album>?> GetAllAlbumsAsync();
    Task<Album?> FindAlbumByNameAsync(string name);
    Task DeleteAlbumAsync(Guid id);
}