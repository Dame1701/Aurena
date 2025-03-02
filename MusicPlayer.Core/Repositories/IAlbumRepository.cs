// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.Repositories;

public interface IAlbumRepository
{
    Task AddOrUpdateAlbumAsync(Album album);
    
    Task<Album?> GetAlbumByIdAsync(Guid id);
    Task<List<Album>> GetAllAlbumsAsync();
    IAsyncEnumerable<Album> GetAllAlbumsAsyncEnumerable();
    
    Task<Album?> FindAlbumByNameAsync(string name);
    
    Task DeleteAlbumAsync(Guid id);
}