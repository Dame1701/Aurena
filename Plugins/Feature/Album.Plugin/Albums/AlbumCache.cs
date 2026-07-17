// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Concurrent;
using Aurena.Core.TypedIds;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Albums;

// The in-memory working set of immutable album snapshots that backs the grid, search hydration, and
// per-album actions. Held as a singleton shared by AlbumMediaLibrary (event handlers, grid load, search)
// and each AlbumScanSession (orphan pruning) — so the cache is one owned collaborator rather than a field
// buried in the library. Entries are AlbumSnapshots frozen at their publish boundary, never live albums.
internal sealed class AlbumCache
{
    private readonly ConcurrentDictionary<AlbumId, Models.AlbumSnapshot> _albums = new();

    public IEnumerable<Models.AlbumSnapshot> Values => _albums.Values;

    // The snapshot is already frozen at the publish boundary (with MediaPool attached, so its ArtworkPath
    // is resolved) — the cache just holds it; there is no live entity to reattach a pool to.
    public void Cache(Models.AlbumSnapshot album)
    {
        _albums[album.Id] = album;
    }

    // Adds albums not already present (the grid-load stream and scan flush never need to overwrite an
    // existing entry).
    public void AddRange(IEnumerable<Models.AlbumSnapshot> albums)
    {
        foreach (var album in albums)
        {
            _albums.TryAdd(album.Id, album);
        }
    }

    public bool TryGet(AlbumId id, out Models.AlbumSnapshot album)
        => _albums.TryGetValue(id, out album!);

    public void Remove(AlbumId id)
    {
        _albums.TryRemove(id, out _);
    }
}