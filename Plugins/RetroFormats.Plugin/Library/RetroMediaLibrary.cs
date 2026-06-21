// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.Services;
using Aurena.Core.TypedIds;
using Aurena.UI;
using Aurena.UI.Icons;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using IconPacks.Avalonia.PhosphorIcons;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Data.Repository;
using RetroFormats.Plugin.Scan;
using RetroFormats.Plugin.Search;
using RetroFormats.Plugin.Settings;

namespace RetroFormats.Plugin.Library;

internal sealed class RetroMediaLibrary : IHostedService, ISearchIndexRebuilder, IMediaScanConsumer
{
    // Summaries stream into the grid in batches; each batch is one UI-thread post + one ItemsRepeater
    // update, so a tiny batch means thousands of posts at HVSC scale. Large enough to slash that churn.
    private const int BatchRetrieveCount = 200;
    private readonly ILogger<RetroMediaLibrary> _logger;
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
        ILogger<RetroMediaLibrary> logger)
    {
        _scanService = scanService;
        _searchService = searchService;
        _settings = settings;
        _serviceScopeFactory = serviceScopeFactory;
        _messageBus = messageBus;
        _logger = logger;

        _messageBus.SubscribeAsync<MediaLibraryRequestItemsEvent>(RequestItemsAsync);
        _messageBus.SubscribeAsync<RetroLibrarySearchItemsEvent>(SearchItemsAsync);
    }

    // --- IMediaScanConsumer ---
    // The retro library is a ByFile consumer: the scan coordinator owns the directory walk and hands
    // it one module file at a time, which it loads into its collection. Begin opens the scan scope and
    // caches, Complete prunes orphans and rebuilds the index.

    public MediaLibraryId Id => MediaLibraryIds.RetroMediaLibraryId;

    public string Label => "Retro Tracks";

    // Matches RetroLibraryPluginViewModel.PluginName so the Scan hub can order tallies by the tab order.
    public string PluginName => "Retro";

    public IconDescriptor Icon => PackIconPhosphorIconsKind.Cpu;

    public ScanMode Mode => ScanMode.ByFile;

    public IReadOnlySet<string> FileExtensions => _scanService.Extensions;

    public async Task<IMediaScanSession> BeginScanAsync(CancellationToken ct)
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

        await _scanService.BeginScanAsync(ct);
        return new Session(this);
    }

    private async Task ConsumeAsync(ScanUnit unit, IProgress<int> progress, CancellationToken ct)
    {
        foreach (var file in unit.Files)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                await _scanService.ScanFileAsync(unit.Pool, file, ct);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Retro scan failed for {FilePath}", file);
            }

            progress.Report(1);
        }
    }

    private async Task CompleteScanAsync(CancellationToken ct)
    {
        try
        {
            var changed = await _scanService.CompleteScanAsync(ct);

            // Index the newly-scanned collections off the same resumable diff (cheap — only the missing
            // ids are indexed). Skipped on cancellation; the partial work was still saved.
            if (!ct.IsCancellationRequested)
            {
                await BuildIndexAsync(ct);
            }

            _messageBus.Publish(new RetroLibraryLoadedEvent());
            _messageBus.Publish(new MediaLibraryScanCompletedEvent(Id, changed, []));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Retro scan completion failed");
        }
        finally
        {
            lock (_scanLock)
            {
                _isScanning = false;
            }
        }
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        NostalgicPlayerBootstrap.Initialize(_settings);

        using var scope = _serviceScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<RetroContext>();
        await context.Database.MigrateAsync(cancellationToken);

        // Build the search index before the grid loads. Awaited here so the startup splash stays up
        // (showing progress) until it finishes; a fast no-op when the persisted index is already
        // current, and resumes mid-build after a crash.
        await BuildIndexAsync(cancellationToken);

        _messageBus.Publish(new RetroLibraryLoadedEvent());
    }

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

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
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
                    _messageBus.Publish(new RetroCollectionsAddedEvent(batch, firstBatch));
                    firstBatch = false;
                    batch = [];
                }
            }

            // Always publish the final batch — even when empty on the first pass — so an emptied
            // library resets the grid instead of leaving stale tiles behind.
            if (batch.Count > 0 || firstBatch)
            {
                _messageBus.Publish(new RetroCollectionsAddedEvent(batch, firstBatch));
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to stream retro collection summaries");
        }
    }

    // Turns a search request into collection + subsong result events. Hits are mapped back to summaries
    // (and subsong rows) by id from the DB, bounded by the ≤20 results each index returns — so the
    // service stays self-contained and never reaches into the grid VM's resident set.
    private async Task SearchItemsAsync(RetroLibrarySearchItemsEvent e)
    {
        if (e.Id != MediaLibraryIds.RetroMediaLibraryId)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(e.SearchTerms))
        {
            _messageBus.Publish(new RetroCollectionSearchResultsEvent([]));
            _messageBus.Publish(new RetroTrackSearchResultsEvent([]));
            return;
        }

        var collectionHits = _searchService.SearchCollections(e.SearchTerms);
        var trackHits = _searchService.SearchTracks(e.SearchTerms);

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
            .ToList();
        _messageBus.Publish(new RetroCollectionSearchResultsEvent(collectionResults));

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
                    trackResults.Add(new RetroTrackSearchResult(track, summary));
                }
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

        _messageBus.Publish(new RetroTrackSearchResultsEvent(trackResults));
    }

    // Forwards the coordinator's per-scan calls back to the library, which holds the scan state. The
    // RetroScanService owns and disposes its own scope inside CompleteScanAsync, so DisposeAsync is a
    // no-op — the unified session contract is satisfied without disturbing that flow.
    private sealed class Session(RetroMediaLibrary library) : IMediaScanSession
    {
        public Task ConsumeAsync(ScanUnit unit, IProgress<int> progress, CancellationToken ct)
        {
            return library.ConsumeAsync(unit, progress, ct);
        }

        public Task CompleteScanAsync(CancellationToken ct)
        {
            return library.CompleteScanAsync(ct);
        }

        public ValueTask DisposeAsync()
        {
            return ValueTask.CompletedTask;
        }
    }
}