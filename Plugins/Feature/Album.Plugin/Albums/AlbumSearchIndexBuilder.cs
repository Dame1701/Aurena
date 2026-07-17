// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Data.Repository;
using Album.Plugin.Search;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Microsoft.Extensions.Logging;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Albums;

// The resumable search-index build, lifted out of AlbumMediaLibrary so its skip/chunk/progress logic
// is unit-testable without the hosted-service or scan-state machinery. Deliberately gate-free: the
// _scanLock/_isRebuilding/State exclusion that keeps a rebuild and a scan off each other's index stays
// in AlbumMediaLibrary (RebuildAsync), which calls this after taking the gate. This class only walks
// ids and indexes the missing ones.
internal sealed class AlbumSearchIndexBuilder
{
    private readonly ILogger<AlbumSearchIndexBuilder> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly ISearchService _searchService;

    public AlbumSearchIndexBuilder(
        ISearchService searchService,
        IMemoryMessageBus messageBus,
        ILogger<AlbumSearchIndexBuilder> logger)
    {
        _searchService = searchService;
        _messageBus = messageBus;
        _logger = logger;
    }

    // Brings the persisted search index in line with the database. Walks the album ids in chunks and
    // indexes only those not already present, so a crash or force-quit mid-build simply resumes next
    // launch (per-batch commits are durable, index writes are idempotent per AlbumId). Progress is
    // reported over the FULL album count from the first chunk — no slow whole-index scan up front —
    // so the splash shows a moving percentage immediately; an already-complete index flies through
    // (every chunk is a handful of fast term seeks) and reports 100% without re-indexing anything.
    public async Task BuildAsync(IAlbumRepository albumRepository, CancellationToken cancellationToken)
    {
        // Immediate feedback before the album-id query so the splash never looks frozen on the
        // previous "Starting…" message. Total == 0 means "preparing".
        _messageBus.Publish(new LibraryIndexingProgressEvent(0, 0));

        var dbIds = await albumRepository.GetAllAlbumIdsAsync();
        if (dbIds.Count == 0)
        {
            return;
        }

        const int indexChunkSize = 500;
        var indexedCount = 0;
        var processed = 0;
        _messageBus.Publish(new LibraryIndexingProgressEvent(processed, dbIds.Count));

        foreach (var chunk in dbIds.Chunk(indexChunkSize))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var alreadyIndexed = _searchService.GetIndexedAlbumIds(chunk);
            var toIndex = chunk.Where(id => !alreadyIndexed.Contains(id)).ToList();

            if (toIndex.Count > 0)
            {
                var albums = await albumRepository.GetAlbumsByIdsWithTracksAsync(toIndex);
                AlbumSearchIndexing.Index(_searchService, albums.Select(Models.AlbumSnapshot.From));
                indexedCount += albums.Count;
            }

            processed += chunk.Length;
            _messageBus.Publish(new LibraryIndexingProgressEvent(processed, dbIds.Count));
        }

        if (indexedCount > 0)
        {
            _logger.LogInformation("Search index build complete — {Count} album(s) indexed", indexedCount);
        }
    }
}