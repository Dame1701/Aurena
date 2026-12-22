// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Aurena.Core.Services;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.UI;
using Aurena.UI.Common;
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Data.Repository;
using RetroFormats.Plugin.Engine;
using RetroFormats.Plugin.Events;
using RetroFormats.Plugin.Scan;
using RetroFormats.Plugin.Search;
using RetroFormats.Plugin.Settings;

namespace RetroFormats.Plugin.Library;

internal sealed class RetroMediaLibrary : IHostedService, ISearchIndexRebuilder, IMediaScanConsumer
{
    // Summaries stream into the grid in batches; each batch is one UI-thread post + one ItemsRepeater
    // update, so a tiny batch means thousands of posts at HVSC scale. Large enough to slash that churn.
    private const int BatchRetrieveCount = 200;

    // The track index holds one doc per subsong, so a single multi-subsong tune (worse, one copied across
    // several pools) can produce dozens of hits for one query. Pull a generous pool of candidates so the
    // min-duration filter below has enough to keep — otherwise a tune whose only long subsong is buried among
    // many short ones is filtered down to nothing and the tune vanishes from search. The most-relevant
    // survivors are then capped to a sane display count.
    private const int TrackSearchCandidateLimit = 500;
    private const int TrackSearchResultLimit = 50;

    // Keeps a whole-pool TracksRemovedEvent under SQLite's WHERE-IN parameter ceiling: a retro pool can hold
    // a hundred thousand subsongs, and the playlist cleanup that consumes the event runs a WHERE-IN.
    private const int TrackRemovalBatchSize = 500;
    private readonly IFolderContentRemover _folderContentRemover;
    private readonly ILogger<RetroMediaLibrary> _logger;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly Lock _scanLock = new();
    private readonly RetroScanService _scanService;
    private readonly RetroSearchService _searchService;
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly RetroFormatsSettings _settings;
    private bool _isRebuilding;
    private bool _isScanning;

    public RetroMediaLibrary(
        RetroScanService scanService,
        RetroSearchService searchService,
        RetroFormatsSettings settings,
        IServiceScopeFactory serviceScopeFactory,
        IMemoryMessageBus messageBus,
        IMediaPoolService mediaPoolService,
        IFolderContentRemover folderContentRemover,
        ILogger<RetroMediaLibrary> logger)
    {
        _scanService = scanService;
        _searchService = searchService;
        _settings = settings;
        _serviceScopeFactory = serviceScopeFactory;
        _messageBus = messageBus;
        _mediaPoolService = mediaPoolService;
        _folderContentRemover = folderContentRemover;
        _logger = logger;

        _messageBus.SubscribeAsync<MediaLibraryRequestItemsEvent>(RequestItemsAsync);
        _messageBus.SubscribeAsync<MediaPoolRemovedEvent>(OnMediaPoolRemovedAsync);
        _messageBus.SubscribeAsync<DeleteCollectionRequestEvent>(OnDeleteCollectionAsync);
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        NostalgicPlayerBootstrap.Initialize(_settings);

        // Build the search index before the grid loads. Awaited here so the startup splash stays up
        // (showing progress) until it finishes; a fast no-op when the persisted index is already
        // current, and resumes mid-build after a crash.
        await BuildIndexAsync(cancellationToken);

        _messageBus.Publish(new RetroLibraryLoadedEvent());
    }

    public Task StopAsync(CancellationToken cancellationToken)
        => Task.CompletedTask;

    // --- IMediaScanConsumer ---
    // The retro library is a ByFile consumer: the scan coordinator owns the directory walk and hands
    // it one module file at a time, which it loads into its collection. Begin opens the scan scope and
    // caches, Complete prunes orphans and rebuilds the index.

    public MediaLibraryId Id => MediaLibraryIds.RetroMediaLibraryId;

    // Matches RetroLibraryPluginViewModel.PluginName so the Scan hub can order tallies by the tab order.
    public string PluginName => "Retro";

    public IconDescriptor Icon => PackIconPhosphorIconsKind.Cpu;

    public IReadOnlySet<string> FileExtensions => _scanService.Extensions;

    public async Task<IMediaScanSession> BeginScanAsync(
        IReadOnlyCollection<MediaPoolId> scannedPoolIds, CancellationToken ct)
    {
        bool skip;
        lock (_scanLock)
        {
            // A search-index rebuild owns the index; opt out of this scan rather than corrupt it.
            skip = _isRebuilding;
            if (!skip)
            {
                _isScanning = true;
            }
        }

        if (skip)
        {
            return NoOpMediaScanSession.Instance;
        }

        try
        {
            // The session owns the scan scope for the whole run; the coordinator disposes it in a
            // finally, which clears the scanning flag (onDisposed) even if the scan never completes.
            return await _scanService.BeginScanAsync(
                scannedPoolIds,
                BuildIndexAsync,
                () =>
                {
                    lock (_scanLock)
                    {
                        _isScanning = false;
                    }
                },
                ct);
        }
        catch
        {
            // The session never came into existence, so the coordinator can't dispose it back to idle —
            // unwind the scanning flag we just set ourselves.
            lock (_scanLock)
            {
                _isScanning = false;
            }

            throw;
        }
    }

    public string Label => "Retro Collections";

    // Force a full re-index: wipe the persisted retro index, then run the same resumable build — which
    // now finds every collection absent and re-indexes it from the current database and current indexing
    // code. Skipped (not queued) if a scan or another rebuild is already running; the busy flag also
    // blocks a scan from starting mid-rebuild.
    public async Task RebuildAsync(CancellationToken cancellationToken)
    {
        lock (_scanLock)
        {
            if (_isScanning || _isRebuilding)
            {
                _logger.LogInformation("Retro search index rebuild skipped — library is busy");
                return;
            }

            _isRebuilding = true;
        }

        try
        {
            _searchService.ClearIndex();
            await BuildIndexAsync(cancellationToken);
        }
        finally
        {
            lock (_scanLock)
            {
                _isRebuilding = false;
            }
        }
    }

    // A media pool was deleted: hard-cascade its collections and subsongs out of the library (DB rows + search
    // index) so nothing orphaned lingers, then re-stream the grid so the removed collections leave it. The
    // removed track ids ride TracksRemovedEvent (chunked under SQLite's WHERE-IN ceiling) so playlists drop
    // any retro tracks they held from the pool.
    private async Task OnMediaPoolRemovedAsync(MediaPoolRemovedEvent e)
    {
        using var scope = _serviceScopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<RetroRepository>();

        var (trackIds, collectionIds) = await repo.GetPoolContentIdsAsync(e.PoolId);
        if (trackIds.Count == 0 && collectionIds.Count == 0)
        {
            return;
        }

        await repo.RemovePoolAsync(e.PoolId);
        _scanService.RemoveFromSearchIndex(collectionIds, trackIds);

        foreach (var batch in trackIds.Chunk(TrackRemovalBatchSize))
        {
            _messageBus.Publish(new TracksRemovedEvent([..batch]));
        }

        _logger.LogInformation(
            "Removed {CollectionCount} collections ({TrackCount} subsongs) after media pool {PoolId} was deleted",
            collectionIds.Count, trackIds.Count, e.PoolId);

        // Re-stream the grid so the deleted pool's collections leave it (the same load the tab does at startup).
        _messageBus.Publish(new RetroLibraryLoadedEvent());
    }

    // The user deleted a single collection (grid tile / detail header menu). Mirrors the album delete
    // (AlbumCommandHandler.DeleteAlbumAsync): DB-first — removing the library rows is the atomic step, and if
    // the optional file delete then fails we are left with orphaned files (harmless, recoverable) rather than a
    // ghost collection row pointing at missing files. Runs inline on this subscriber's serial lane, the
    // concurrency guard for the shared retro DB + search index.
    private async Task OnDeleteCollectionAsync(DeleteCollectionRequestEvent e)
    {
        using var scope = _serviceScopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<RetroRepository>();

        // Read the directory, pool and module files before the delete stages the rows away — the file
        // cleanup below needs all three, and the subsong rows are where the file paths live.
        var collection = await repo.GetCollectionWithTracksAsync(e.Id);
        if (collection is null)
        {
            _logger.LogWarning("DeleteCollection: collection {Id} not found", e.Id);
            return;
        }

        var directoryPath = collection.DirectoryPath;
        var poolId = collection.MediaPoolId;
        var ownedPaths = e.Scope == FileDeletionScope.None
            ? []
            : RetroFileInventory.OwnedPaths(collection.Tracks, _mediaPoolService);

        var removedTrackIds = await repo.DeleteCollectionAsync(e.Id);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork<RetroContext>>().SaveChangesAsync();

        // Keep the persisted index in step with the delete; otherwise the stale docs would keep matching
        // searches that then fail to hydrate.
        _scanService.RemoveFromSearchIndex([e.Id], removedTrackIds);

        _messageBus.Publish(new RetroCollectionRemovedEvent(e.Id));

        // Chunk under SQLite's WHERE-IN ceiling (the playlist cleanup that consumes this runs a WHERE-IN).
        foreach (var batch in removedTrackIds.Chunk(TrackRemovalBatchSize))
        {
            _messageBus.Publish(new TracksRemovedEvent([..batch]));
        }

        if (e.Scope == FileDeletionScope.None || poolId is not { } poolIdValue)
        {
            return;
        }

        var directory = _mediaPoolService.Resolve(poolIdValue, directoryPath);

        // Safety: only ever delete a fully-resolved absolute path. A relative path (or a pool that has gone)
        // means resolution failed, and deleting it would target the process working directory.
        if (_mediaPoolService.GetById(poolIdValue) is not { } pool || !Path.IsPathRooted(directory))
        {
            return;
        }

        try
        {
            // Removes the collection's own modules and, unless the user asked for the whole folder, nothing
            // else — a folder shared with an album's tracks or the user's own files keeps them. Each removal
            // honours the "move deleted files to the Trash" preference; permanent delete when off.
            await _folderContentRemover.RemoveAsync(directory, ownedPaths, e.Scope, pool.RootPath);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "DeleteCollection: failed to delete files under '{Path}'", directory);
            _messageBus.Publish(new RetroCollectionDeleteFailedEvent(e.Id,
                $"The collection was removed from your library, but its files could not be deleted. {FriendlyError.Describe(ex)}"));
        }
    }

    // Brings the persisted retro search index in line with the database. Walks the collection ids in
    // chunks and indexes only those not already present, so a crash mid-build simply resumes next
    // launch (per-chunk commits are durable, index writes are idempotent per CollectionId). Each chunk
    // is one batched DB load + two Lucene commits — committing per collection fsyncs once per
    // collection, which stalls the first HVSC build for minutes. Progress is reported over the full
    // collection count so the splash shows a moving percentage; an already-complete index flies through
    // (every chunk is a handful of fast term seeks).
    private async Task BuildIndexAsync(CancellationToken ct)
    {
        const int indexChunkSize = 500;

        // Immediate feedback before the id query so the splash never looks frozen. Total == 0 = preparing.
        _messageBus.Publish(new LibraryIndexingProgressEvent(0, 0));

        using var scope = _serviceScopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<RetroRepository>();

        var ids = await repo.GetAllCollectionIdsAsync(ct);
        if (ids.Count == 0)
        {
            return;
        }

        var indexedCount = 0;
        var processed = 0;
        _messageBus.Publish(new LibraryIndexingProgressEvent(processed, ids.Count));

        foreach (var chunk in ids.Chunk(indexChunkSize))
        {
            ct.ThrowIfCancellationRequested();

            var alreadyIndexed = _searchService.GetIndexedCollectionIds(chunk);
            var toIndex = chunk.Where(id => !alreadyIndexed.Contains(id)).ToList();
            if (toIndex.Count > 0)
            {
                var collections = await repo.GetCollectionsWithTracksByIdsAsync(toIndex, ct);
                _searchService.IndexCollections(collections);
                indexedCount += collections.Count;
            }

            processed += chunk.Length;
            _messageBus.Publish(new LibraryIndexingProgressEvent(processed, ids.Count));
        }

        if (indexedCount > 0)
        {
            _logger.LogInformation("Retro search index build complete — {Count} collection(s) indexed",
                indexedCount);
        }
    }

    // Streams track-less grid summaries back to the library view in batches, in response to the host's
    // load request. The grid never holds a single RetroTrack — a collection's tracks are hydrated on
    // demand when it is opened.
    private async Task RequestItemsAsync(MediaLibraryRequestItemsEvent e)
    {
        if (e.Id != MediaLibraryIds.RetroMediaLibraryId)
        {
            return;
        }

        var batch = new List<RetroCollectionSummary>();
        var firstBatch = true;

        try
        {
            await foreach (var summary in _scanService.StreamCollectionSummariesAsync(
                               _settings.MinSubsongDurationSeconds))
            {
                batch.Add(summary);
                if (batch.Count >= BatchRetrieveCount)
                {
                    _messageBus.Publish(new RetroCollectionsAddedEvent([..batch], firstBatch));
                    firstBatch = false;
                    batch = [];
                }
            }

            // Always publish the final batch — even when empty on the first pass — so an emptied
            // library resets the grid instead of leaving stale tiles behind.
            if (batch.Count > 0 || firstBatch)
            {
                _messageBus.Publish(new RetroCollectionsAddedEvent([..batch], firstBatch));
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to stream retro collection summaries");
        }
    }

    // The matched collections + subsong rows for a query, which the retro global-search provider maps to
    // unified results. Hits are mapped back to summaries (and subsong rows) by id from the DB, bounded by
    // the ≤20 results each index returns — so the service stays self-contained and never reaches into the
    // grid VM's resident set. Returns empty for a blank query.
    public async Task<RetroSearchResults> SearchForResultsAsync(string searchTerms)
    {
        if (string.IsNullOrWhiteSpace(searchTerms))
        {
            return new RetroSearchResults([], []);
        }

        var collectionHits = _searchService.SearchCollections(searchTerms);
        var trackHits = _searchService.SearchTracks(searchTerms, TrackSearchCandidateLimit);

        using var scope = _serviceScopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<RetroRepository>();

        // One bounded summary fetch covers both the collection hits and the collections the subsong
        // hits belong to.
        var summaryIds = collectionHits.Concat(trackHits.Select(h => h.CollectionId)).Distinct().ToList();
        var summariesById = (await repo.GetCollectionSummariesByIdsAsync(summaryIds))
            .ToDictionary(s => s.Id);

        var collectionResults = collectionHits
            .Where(summariesById.ContainsKey)
            .Select(id => summariesById[id])
            .ToImmutableArray();

        var trackResults = new List<RetroTrackSearchResult>(trackHits.Count);
        if (trackHits.Count > 0)
        {
            var tracksById = (await repo.GetTracksByIdsAsync(trackHits.Select(h => h.TrackId).ToList()))
                .ToDictionary(t => t.Id);

            // The index holds every subsong, so apply the same min-duration filter the library uses
            // (zero duration = unknown length, always kept) — otherwise search surfaces the short
            // subsongs the grid and open list hide.
            var minDuration = _settings.MinSubsongDurationSeconds > 0
                ? TimeSpan.FromSeconds(_settings.MinSubsongDurationSeconds)
                : TimeSpan.Zero;

            foreach (var (trackId, collectionId) in trackHits)
            {
                if (tracksById.TryGetValue(trackId, out var track)
                    && summariesById.TryGetValue(collectionId, out var summary)
                    && (track.Duration == TimeSpan.Zero || track.Duration >= minDuration))
                {
                    trackResults.Add(new RetroTrackSearchResult(RetroTrackSnapshot.From(track), summary));
                }
            }

            // Keep the most-relevant survivors (trackResults is still in Lucene relevance order here) before
            // the file grouping below discards that order — so the display cap drops the least-relevant hits,
            // not whichever files sort last alphabetically.
            if (trackResults.Count > TrackSearchResultLimit)
            {
                trackResults.RemoveRange(TrackSearchResultLimit, trackResults.Count - TrackSearchResultLimit);
            }

            // Lucene returns hits in relevance order, which scatters a file's subsongs; group them by
            // file and run each file's rows in subsong order so the "(1)/(2)/(3)" numbering reads in
            // sequence.
            trackResults.Sort((a, b) =>
            {
                var byFile = string.Compare(a.Track.DisplayFileName, b.Track.DisplayFileName,
                    StringComparison.OrdinalIgnoreCase);
                return byFile != 0 ? byFile : a.Track.SubsongIndex.CompareTo(b.Track.SubsongIndex);
            });
        }

        return new RetroSearchResults(collectionResults, [.. trackResults]);
    }
}