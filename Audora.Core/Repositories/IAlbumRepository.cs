// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using Audora.Core.TypedIds;

namespace Audora.Core.Repositories;

public interface IAlbumRepository
{
    Task AddOrUpdateAlbumAsync(Album album);
    
    Task<Album?> GetAlbumByIdAsync(AlbumId id);
    Task<List<Album>> GetAllAlbumsAsync();
    IAsyncEnumerable<Album> GetAllAlbumsAsyncEnumerable();
    
    Task<Album?> FindAlbumByNameAsync(string name);
    
    Task DeleteAlbumAsync(Guid id);
}