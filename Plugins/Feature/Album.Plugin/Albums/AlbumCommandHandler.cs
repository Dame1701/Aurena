// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Events;
using Album.Plugin.Search;
using Aurena.Core.Services;

namespace Album.Plugin.Albums;

// The album mutation-handler bodies, moved out of AlbumMediaLibrary so the coordinator stays a thin
// lifecycle + scan-consumer + index-rebuild hub and these write paths are unit-testable. This is a
// plain collaborator: it MUST NOT subscribe to the bus. AlbumMediaLibrary is the single album
// subscriber on purpose (its serial queue is the concurrency guard for the shared album DB + cache),
// so all Subscribe/SubscribeAsync wiring stays there and delegates each body to this class.
internal sealed class AlbumCommandHandler
{
    private readonly AlbumCache _cache;
    private readonly ISearchService _searchService;

    public AlbumCommandHandler(AlbumCache cache, ISearchService searchService)
    {
        _cache = cache;
        _searchService = searchService;
    }

    public void OnAlbumAdded(AlbumAddedEvent e)
    {
        _cache.Cache(e.Album);
    }

    public void OnAlbumUpdated(AlbumUpdatedEvent e)
    {
        _cache.Cache(e.Album);
        AlbumSearchIndexing.Index(_searchService, [e.Album]);
    }
}
