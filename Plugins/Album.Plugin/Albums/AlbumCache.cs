// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Concurrent;
using Aurena.Core;
using Aurena.Core.TypedIds;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Albums;

// The live in-memory working set that backs the grid, search hydration, and per-album actions. Held as
// a singleton shared by AlbumMediaLibrary (event handlers, grid load, search) and each AlbumScanSession
// (orphan pruning) — so the cache is one owned collaborator rather than a field buried in the library.
internal sealed class AlbumCache(IMediaPoolService mediaPoolService)
{
    private readonly ConcurrentDictionary<AlbumId, Models.Album> _albums = new();

    public IEnumerable<Models.Album> Values => _albums.Values;

    // Track FilePaths stay pool-relative; MediaPool is reattached from the stored MediaPoolId so the
    // entry stays resolvable regardless of whether the event publisher set it.
    public void Cache(Models.Album album)
    {
        album.MediaPool ??= mediaPoolService.GetById(album.MediaPoolId);
        _albums[album.Id] = album;
    }

    // Adds albums not already present (the grid-load stream and scan flush never need to overwrite an
    // existing entry).
    public void AddRange(IEnumerable<Models.Album> albums)
    {
        foreach (var album in albums)
        {
            _albums.TryAdd(album.Id, album);
        }
    }

    public bool TryGet(AlbumId id, out Models.Album album)
    {
        return _albums.TryGetValue(id, out album!);
    }

    public void Remove(AlbumId id)
    {
        _albums.TryRemove(id, out _);
    }
}
