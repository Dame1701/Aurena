// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Data.Repository;
using Album.Plugin.Events;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Reconciliation;
using Aurena.Core.TrackIndex;
using Aurena.Core.TypedIds;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Tracks;

// The Album supplier for the smart-playlist facet read model. Maps the plugin's own model down to the
// shared TrackFacets contract and pushes it through ITrackIndex whenever albums change — the
// anti-corruption boundary lives here, on the supplier side, so the index never sees an AlbumTrack. A
// full reconcile on scan-completed backfills existing libraries (idempotent upserts); a failed reconcile
// batch queues its albums for durable per-album retry rather than aborting the whole library.
internal sealed class AlbumTrackIndexer : IHostedService
{
    private const int UpsertBatchSize = 500;
    private static readonly SourceId Source = AlbumFacetMapper.Source;

    private readonly ITrackIndex _index;
    private readonly ILogger<AlbumTrackIndexer> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IReconciliationQueue _reconciliationQueue;
    private readonly IServiceScopeFactory _scopeFactory;

    public AlbumTrackIndexer(
        IMemoryMessageBus messageBus,
        ITrackIndex index,
        IReconciliationQueue reconciliationQueue,
        IServiceScopeFactory scopeFactory,
        ILogger<AlbumTrackIndexer> logger)
    {
        _messageBus = messageBus;
        _index = index;
        _reconciliationQueue = reconciliationQueue;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _messageBus.SubscribeAsync<AlbumAddedEvent>(e => UpsertAsync(e.Album));
        _messageBus.SubscribeAsync<AlbumUpdatedEvent>(e => UpsertAsync(e.Album));
        _messageBus.SubscribeAsync<TracksRemovedEvent>(OnTracksRemovedAsync);
        _messageBus.SubscribeAsync<MediaLibraryScanCompletedEvent>(_ => ReconcileAsync());
        _messageBus.SubscribeAsync<AlbumIndexBackfillRequestedEvent>(_ => BackfillIfEmptyAsync());

        // One-time back-fill for a library that pre-dates the index (no scan has happened since the feature
        // shipped, so none of the events above have populated it). Dispatched onto this subscriber's serial
        // queue (not run inline) so host startup isn't blocked, while still serialising against the
        // upsert/remove/reconcile handlers that touch the same index. Skipped once the index is warm.
        _messageBus.Publish(new AlbumIndexBackfillRequestedEvent());
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
        => Task.CompletedTask;

    private async Task BackfillIfEmptyAsync()
    {
        try
        {
            if (await _index.CountAsync(Source) == 0)
            {
                await ReconcileAsync();
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to back-fill the smart-playlist index on startup");
        }
    }

    private async Task UpsertAsync(Models.AlbumSnapshot album)
    {
        try
        {
            await _index.UpsertAsync(AlbumFacetMapper.ToFacets(album));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to index album {AlbumId} for smart playlists; queuing for retry",
                album.Id);
            await _reconciliationQueue
                .EnqueueAsync(AlbumIndexReconciliationHandler.ReconciliationKind, album.Id.ToString(), ex.Message);
        }
    }

    private async Task OnTracksRemovedAsync(TracksRemovedEvent e)
    {
        try
        {
            await _index.RemoveAsync(Source, e.TrackIds);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to remove {Count} tracks from the smart-playlist index", e.TrackIds.Length);
        }
    }

    // Re-project the whole library into the index. Idempotent upserts, so it doubles as the one-time
    // backfill for libraries that pre-date the index. The source is streamed album-by-album rather than
    // loaded whole, so memory stays bounded to one batch even on a million-track library. Batches are
    // album-aligned (an album is never split across a transaction); a failed batch queues its albums for
    // per-album retry and the loop carries on, so one bad album can't stop the rest of the library indexing.
    private async Task ReconcileAsync()
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var repository = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();

            var batch = new List<TrackFacets>();
            var batchAlbums = new List<Models.Album>();

            await foreach (var album in repository.GetAllAlbumsWithTracksAsyncEnumerable())
            {
                // Freeze the live DB album to the immutable snapshot the mapper now consumes. This is the
                // full-library reproject (background), so the per-album track copy is acceptable.
                batch.AddRange(AlbumFacetMapper.ToFacets(Models.AlbumSnapshot.From(album)));
                batchAlbums.Add(album);

                if (batch.Count >= UpsertBatchSize)
                {
                    await FlushBatchAsync(batch, batchAlbums);
                    batch = [];
                    batchAlbums = [];
                }
            }

            if (batch.Count > 0)
            {
                await FlushBatchAsync(batch, batchAlbums);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to reconcile the smart-playlist index after a scan");
        }
    }

    private async Task FlushBatchAsync(List<TrackFacets> facets, List<Models.Album> albums)
    {
        try
        {
            await _index.UpsertAsync(facets);
        }
        catch (Exception ex)
        {
            // The whole batch rolled back, so every album in it may be unindexed. Queue each for durable
            // per-album retry — the good ones succeed on retry and self-remove; only a genuinely bad album
            // keeps failing until it parks at the attempt cap.
            _logger.LogWarning(ex, "Failed to index a batch of {Count} albums; queuing them for retry",
                albums.Count);
            foreach (var album in albums)
            {
                await _reconciliationQueue
                    .EnqueueAsync(AlbumIndexReconciliationHandler.ReconciliationKind, album.Id.ToString(), ex.Message);
            }
        }
    }
}