// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using Audora.Core.TypedIds;

namespace Audora.Core.Repositories;

public interface IPlaylistRepository
{
    Task AddOrUpdateAsync(Playlist album);
    
    Task<Playlist?> GetPlaylistByIdAsync(PlaylistId id);
    Task<List<Playlist>> GetAllPlaylistsAsync();
    IAsyncEnumerable<Playlist> GetAllPlaylistsAsyncEnumerable();
    
    Task<Playlist?> FindPlaylistByNameAsync(string name);
    
    Task DeletePlaylistAsync(PlaylistId id);
}