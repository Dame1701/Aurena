// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Data.Repository;
using Album.Plugin.Events;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Reconciliation;
using Aurena.Core.SmartPlaylists;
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
    private const string SourceId = AlbumFacetMapper.SourceId;
    private const int UpsertBatchSize = 500;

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
        _messageBus.SubscribeAsync<AlbumAddedEvent>(e => UpsertAsync(e.Album)).BindToApplicationLifetime();
        _messageBus.SubscribeAsync<AlbumUpdatedEvent>(e => UpsertAsync(e.Album)).BindToApplicationLifetime();
        _messageBus.SubscribeAsync<TracksRemovedEvent>(OnTracksRemovedAsync).BindToApplicationLifetime();
        _messageBus.SubscribeAsync<MediaLibraryScanCompletedEvent>(_ => ReconcileAsync()).BindToApplicationLifetime();

        // One-time back-fill for a library that pre-dates the index (no scan has happened since the
        // feature shipped, so none of the events above have populated it). Runs in the background so it
        // never blocks host startup; ongoing changes stay event-driven. Skipped once the index is warm.
        _ = Task.Run(BackfillIfEmptyAsync, CancellationToken.None);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    private async Task BackfillIfEmptyAsync()
    {
        try
        {
            if (await _index.CountAsync(SourceId).ConfigureAwait(false) == 0)
            {
                await ReconcileAsync().ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to back-fill the smart-playlist index on startup");
        }
    }

    private async Task UpsertAsync(Models.Album album)
    {
        try
        {
            await _index.UpsertAsync(AlbumFacetMapper.ToFacets(album)).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to index album {AlbumId} for smart playlists; queuing for retry",
                album.Id);
            await _reconciliationQueue
                .EnqueueAsync(AlbumIndexReconciliationHandler.ReconciliationKind, album.Id.ToString(), ex.Message)
                .ConfigureAwait(false);
        }
    }

    private async Task OnTracksRemovedAsync(TracksRemovedEvent e)
    {
        try
        {
            await _index.RemoveAsync(SourceId, e.TrackIds).ConfigureAwait(false);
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

            await foreach (var album in repository.GetAllAlbumsWithTracksAsyncEnumerable().ConfigureAwait(false))
            {
                batch.AddRange(AlbumFacetMapper.ToFacets(album));
                batchAlbums.Add(album);

                if (batch.Count >= UpsertBatchSize)
                {
                    await FlushBatchAsync(batch, batchAlbums).ConfigureAwait(false);
                    batch = [];
                    batchAlbums = [];
                }
            }

            if (batch.Count > 0)
            {
                await FlushBatchAsync(batch, batchAlbums).ConfigureAwait(false);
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
            await _index.UpsertAsync(facets).ConfigureAwait(false);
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
                    .EnqueueAsync(AlbumIndexReconciliationHandler.ReconciliationKind, album.Id.ToString(), ex.Message)
                    .ConfigureAwait(false);
            }
        }
    }
}