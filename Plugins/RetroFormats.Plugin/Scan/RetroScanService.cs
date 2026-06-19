// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Runtime.CompilerServices;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Polycode.NostalgicPlayer.Kit.Containers;
using Polycode.NostalgicPlayer.Kit.Interfaces;
using Polycode.NostalgicPlayer.Kit.Streams;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Data.Repository;
using RetroFormats.Plugin.Engine;
using RetroFormats.Plugin.Library;
using RetroFormats.Plugin.Registry;

namespace RetroFormats.Plugin.Scan;

internal sealed class RetroScanService(
    RetroAgentRegistry registry,
    IServiceScopeFactory serviceScopeFactory,
    IMediaPoolService mediaPoolService,
    IMemoryMessageBus messageBus,
    ILogger<RetroScanService> logger)
{
    // Flush the staged tracks to disk and clear the change tracker this often (in files), so a full
    // HVSC ingest keeps a small tracked graph instead of accumulating ~58k entities for one final save.
    private const int FlushInterval = 500;

    // Per-scan session state, held between BeginScanAsync and CompleteScanAsync. The scan coordinator
    // runs one scan at a time, so a single set of fields is safe.
    private IServiceScope? _scanScope;
    private RetroRepository? _scanRepo;
    private RetroContext? _scanContext;
    private IUnitOfWork<RetroContext>? _scanUnitOfWork;
    private ScanState? _scanState;
    private List<MediaPool> _scanPools = [];
    private HashSet<MediaPoolId> _scanPoolsWithTracks = [];

    // The retro file extensions, exposed as this consumer's file-type filter for the scan coordinator.
    public IReadOnlySet<string> Extensions => registry.Extensions;

    // Opens the scan scope and loads the find-or-update caches. The coordinator owns the directory
    // walk and feeds files in via ScanFileAsync.
    public async Task BeginScanAsync(CancellationToken ct)
    {
        _scanScope = serviceScopeFactory.CreateScope();
        _scanRepo = _scanScope.ServiceProvider.GetRequiredService<RetroRepository>();
        _scanContext = _scanScope.ServiceProvider.GetRequiredService<RetroContext>();
        _scanUnitOfWork = _scanScope.ServiceProvider.GetRequiredService<IUnitOfWork<RetroContext>>();

        // Bulk-ingest tuning: detect changes manually right before each flush rather than on every Add,
        // so a 58k-subsong scan doesn't re-scan a growing graph per entity.
        _scanContext.ChangeTracker.AutoDetectChangesEnabled = false;

        _scanPools = (await mediaPoolService.GetAllAsync()).ToList();

        var existing = await _scanRepo.GetAllCollectionsAsync(ct);
        var collectionCache = existing
            .GroupBy(c => (c.DirectoryPath, c.MediaPoolId))
            .ToDictionary(g => g.Key, g => g.First());

        // A pool with no track rows yet is a first scan, so we can skip the per-subsong existence
        // lookup for it entirely; pools that already have rows still need find-or-update.
        _scanPoolsWithTracks = await _scanRepo.GetPoolIdsWithTracksAsync(ct);

        _scanState = new ScanState(collectionCache, _scanContext, _scanUnitOfWork);

        // The coordinator walks every pool, so every pool is in scope for orphan reconciliation —
        // including one that is now empty (its stale collections must still be pruned). A pool with no
        // retro files never reaches ScanFileAsync, so record the scanned set here, not per file.
        foreach (var pool in _scanPools)
        {
            _scanState.ScannedPoolIds.Add(pool.Id);
        }
    }

    // Scans one file into its collection, flushing the staged graph every FlushInterval files.
    public async Task ScanFileAsync(MediaPool pool, string absolutePath, CancellationToken ct)
    {
        if (_scanRepo is null || _scanState is null)
        {
            return;
        }

        var state = _scanState;

        // First scan of a pool (no track rows yet) can skip the per-subsong existence lookup. Cheap to
        // re-set per file, and avoids tracking pool transitions in the per-file walk.
        state.SkipFindForCurrentPool = !_scanPoolsWithTracks.Contains(pool.Id);

        await ScanFileIntoCollectionAsync(_scanRepo, pool, absolutePath, ct, state);

        if (++state.FilesSinceFlush >= FlushInterval)
        {
            await FlushAsync(state, ct);
        }
    }

    // Prunes orphans, saves, and returns the number of collections added or genuinely changed.
    public async Task<int> CompleteScanAsync(CancellationToken ct)
    {
        if (_scanRepo is null || _scanState is null || _scanContext is null || _scanUnitOfWork is null)
        {
            return 0;
        }

        try
        {
            // A cancelled scan never visited every file, so its touched-collection set is incomplete —
            // pruning then would delete collections that were simply not reached yet. Only prune on a
            // full run; either way, persist what was staged (with None, so a cancelled token can't abort
            // the save of work already done).
            if (!ct.IsCancellationRequested)
            {
                await RemoveOrphanedTracksAsync(_scanRepo, _scanPools, ct);
                await RemoveOrphanedCollectionsAsync(_scanRepo, _scanState, ct);
            }

            _scanContext.ChangeTracker.DetectChanges();
            await _scanUnitOfWork.SaveChangesAsync(CancellationToken.None);

            return _scanState.NewlyCreatedCollectionIds.Count + _scanState.ReportedUpdatedCollectionIds.Count;
        }
        finally
        {
            _scanScope?.Dispose();
            _scanScope = null;
            _scanRepo = null;
            _scanContext = null;
            _scanUnitOfWork = null;
            _scanState = null;
            _scanPools = [];
            _scanPoolsWithTracks = [];
        }
    }

    // Persist what's been staged since the last flush, then detach it so the tracked graph (and thus
    // the cost of the next DetectChanges) stays bounded. New collections are saved before they are
    // detached, so later tracks in the same directory still reference them by id from the cache.
    private static async Task FlushAsync(ScanState state, CancellationToken ct)
    {
        state.FilesSinceFlush = 0;
        state.Context.ChangeTracker.DetectChanges();
        await state.UnitOfWork.SaveChangesAsync(ct);
        state.Context.ChangeTracker.Clear();
    }

    private static async Task RemoveOrphanedTracksAsync(RetroRepository repo, List<MediaPool> pools,
        CancellationToken ct)
    {
        var poolLookup = pools.ToDictionary(p => p.Id);
        var allTracks = await repo.GetAllTracksAsync(ct);

        foreach (var track in allTracks)
        {
            if (!track.MediaPoolId.HasValue || !poolLookup.TryGetValue(track.MediaPoolId.Value, out var pool))
            {
                repo.RemoveTrack(track);
                continue;
            }

            var absolutePath = Path.GetFullPath(pool.ToAbsolute(track.FilePath));
            if (!File.Exists(absolutePath))
            {
                repo.RemoveTrack(track);
            }
        }
    }

    private static async Task RemoveOrphanedCollectionsAsync(RetroRepository repo, ScanState state,
        CancellationToken ct)
    {
        var orphaned = await repo.GetOrphanedCollectionsAsync(state.ScannedPoolIds, state.TouchedCollectionIds, ct);
        repo.RemoveCollections(orphaned);
    }

    private async Task ScanFileIntoCollectionAsync(RetroRepository repo, MediaPool pool, string absolutePath,
        CancellationToken ct, ScanState state)
    {
        var normalizedRoot = Path.GetFullPath(pool.RootPath).TrimEnd(Path.DirectorySeparatorChar) +
                             Path.DirectorySeparatorChar;
        if (!Path.GetFullPath(absolutePath).StartsWith(normalizedRoot, StringComparison.Ordinal))
        {
            return;
        }

        var agent = registry.CreateAgent(absolutePath);
        if (agent is null)
        {
            logger.LogWarning("Retro: no agent for {Path}", absolutePath);
            return;
        }

        using var loader = new SimpleLoader(absolutePath);
        using var fileStream = loader.OpenFile();
        var moduleStream = new ModuleStream(fileStream, false);
        var fileInfo = new PlayerFileInfo(absolutePath, moduleStream, loader);

        if (agent.Load(fileInfo, out var loadError) != AgentResult.Ok)
        {
            logger.LogWarning("Retro: Load() failed for {Path}: {Error}", absolutePath, loadError);
            return;
        }

        if (!agent.InitPlayer(out var initError))
        {
            logger.LogWarning("Retro: InitPlayer() failed for {Path}: {Error}", absolutePath, initError);
            return;
        }

        var dummyChannels = new DirectPcmChannel[IChannel.MaxNumberOfChannels];
        for (var i = 0; i < dummyChannels.Length; i++)
        {
            dummyChannels[i] = new DirectPcmChannel();
        }

        agent.VirtualChannels = dummyChannels;

        DurationInfo[]? durationInfo = null;
        if (agent is IDuration durationAgent)
        {
            durationInfo = durationAgent.CalculateDuration();
        }

        var subsongCount = durationInfo?.Length ?? agent.SubSongs?.Number ?? 1;
        if (subsongCount == 0)
        {
            logger.LogWarning("Retro: subsong count is 0 for {Path}, skipping", absolutePath);
            agent.CleanupPlayer();
            return;
        }

        var baseName = string.IsNullOrWhiteSpace(agent.Title)
            ? Path.GetFileNameWithoutExtension(absolutePath)
            : agent.Title;

        var subsongNames = new string[subsongCount];
        for (var i = 0; i < subsongCount; i++)
        {
            // Untitled subsongs (the common case for SID tunes) take the parent tune's name — its
            // embedded title, or the file name when it has none — disambiguated by the row's subsong
            // number in the UI, rather than a generic "Subtune" placeholder.
            var title = subsongCount > 1 ? agent.SubSongs?.GetSongTitle(i) : null;
            subsongNames[i] = title.OrFallback(baseName);
        }

        agent.CleanupPlayer();

        var relativePath = pool.ToRelative(absolutePath);
        var dateAdded = File.GetCreationTime(absolutePath);
        var collection = GetOrCreateCollection(repo, pool, relativePath, state);

        // Tracks whether this file added or genuinely altered a subsong, so a pre-existing collection
        // is reported "updated" once. Compared in-memory (not via the change tracker) because the
        // batch flush clears the tracker mid-scan.
        var collectionChanged = false;

        for (var i = 0; i < subsongCount; i++)
        {
            if (ct.IsCancellationRequested)
            {
                return;
            }

            var duration = durationInfo != null && i < durationInfo.Length
                ? durationInfo[i].TotalTime
                : TimeSpan.Zero;
            var name = subsongNames[i];

            // First scan of this pool: nothing to find, so skip the per-subsong SELECT and just add.
            var existing = state.SkipFindForCurrentPool
                ? null
                : await repo.FindTrackAsync(pool.Id, relativePath, i, ct);

            if (existing is null)
            {
                repo.AddTrack(new RetroTrack(relativePath)
                {
                    Name = name,
                    Index = i + 1,
                    SubsongIndex = i,
                    Duration = duration,
                    MediaPoolId = pool.Id,
                    DateAdded = dateAdded,
                    CollectionId = collection.Id
                });
                collectionChanged = true;
            }
            else
            {
                if (existing.Name != name || existing.Duration != duration)
                {
                    collectionChanged = true;
                }

                existing.Name = name;
                existing.Duration = duration;
                existing.MediaPoolId = pool.Id;
                existing.CollectionId = collection.Id;
            }
        }

        if (collectionChanged)
        {
            ReportCollectionChange(collection, pool, state);
        }
    }

    private RetroCollection GetOrCreateCollection(RetroRepository repo, MediaPool pool,
        string relativePath, ScanState state)
    {
        var rawDir = Path.GetDirectoryName(relativePath) ?? string.Empty;
        var dirPath = rawDir.Replace('\\', '/');
        var key = (dirPath, (MediaPoolId?)pool.Id);

        if (!state.CollectionCache.TryGetValue(key, out var collection))
        {
            var name = string.IsNullOrEmpty(dirPath)
                ? pool.Name
                : dirPath.Split('/', StringSplitOptions.RemoveEmptyEntries).Last();
            collection = new RetroCollection
            {
                Name = name,
                DirectoryPath = dirPath,
                MediaPoolId = pool.Id
            };
            repo.AddCollection(collection);
            state.CollectionCache[key] = collection;
            state.NewlyCreatedCollectionIds.Add(collection.Id);
            messageBus.Publish(new MediaScanItemFoundEvent(
                MediaLibraryIds.RetroMediaLibraryId, pool.Id, collection.Name, string.Empty, dirPath,
                MediaScanItemStatus.Added));
        }

        state.TouchedCollectionIds.Add(collection.Id);
        return collection;
    }

    // Surface a pre-existing collection the scan changed (subsong added or name/duration changed),
    // at most once per scan. Collections created this scan are already reported as "found" (New), so
    // they're skipped here; an unchanged re-scan reports nothing.
    private void ReportCollectionChange(RetroCollection collection, MediaPool pool, ScanState state)
    {
        if (state.NewlyCreatedCollectionIds.Contains(collection.Id) ||
            !state.ReportedUpdatedCollectionIds.Add(collection.Id))
        {
            return;
        }

        messageBus.Publish(new MediaScanItemFoundEvent(
            MediaLibraryIds.RetroMediaLibraryId, pool.Id, collection.Name, string.Empty,
            collection.DirectoryPath, MediaScanItemStatus.Updated));
    }

    // Streams track-less grid summaries (no pool lookup needed — summaries carry no file paths).
    public async IAsyncEnumerable<RetroCollectionSummary> StreamCollectionSummariesAsync(
        int minSubsongDurationSeconds,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        using var scope = serviceScopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<RetroRepository>();

        await foreach (var summary in repo
                           .GetAllCollectionSummariesAsyncEnumerable(minSubsongDurationSeconds)
                           .WithCancellation(ct))
        {
            yield return summary;
        }
    }

    // Hydrates one collection on open: loads its tracks, resolves paths to absolute via the pool, and
    // applies the same ordering + min-duration filter the old load-everything path did per collection.
    public async Task<RetroCollection?> LoadCollectionWithTracksAsync(RetroCollectionId id,
        IReadOnlyDictionary<MediaPoolId, MediaPool> pools, int minSubsongDurationSeconds = 0)
    {
        using var scope = serviceScopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<RetroRepository>();

        var collection = await repo.GetCollectionWithTracksAsync(id);
        if (collection is null)
        {
            return null;
        }

        if (collection.MediaPoolId.HasValue && pools.TryGetValue(collection.MediaPoolId.Value, out var pool))
        {
            foreach (var track in collection.Tracks)
            {
                track.FilePath = pool.ToAbsolute(track.FilePath);
            }
        }

        var minDuration = minSubsongDurationSeconds > 0
            ? TimeSpan.FromSeconds(minSubsongDurationSeconds)
            : TimeSpan.Zero;

        var ordered = collection.Tracks.OrderBy(t => t.Index).ThenBy(t => t.SubsongIndex);
        collection.Tracks = minDuration > TimeSpan.Zero
            ? [.. ordered.Where(t => t.Duration == TimeSpan.Zero || t.Duration >= minDuration)]
            : [.. ordered];

        return collection;
    }

    private sealed class ScanState(
        Dictionary<(string DirPath, MediaPoolId? PoolId), RetroCollection> collectionCache,
        RetroContext context,
        IUnitOfWork<RetroContext> unitOfWork)
    {
        public Dictionary<(string DirPath, MediaPoolId? PoolId), RetroCollection> CollectionCache => collectionCache;
        public HashSet<RetroCollectionId> TouchedCollectionIds { get; } = [];
        public HashSet<MediaPoolId> ScannedPoolIds { get; } = [];

        // Collections created during this scan (reported as "found"/New) and pre-existing collections
        // already reported as "updated" — together they keep each collection to one found-list row.
        public HashSet<RetroCollectionId> NewlyCreatedCollectionIds { get; } = [];
        public HashSet<RetroCollectionId> ReportedUpdatedCollectionIds { get; } = [];
        public RetroContext Context => context;
        public IUnitOfWork<RetroContext> UnitOfWork => unitOfWork;

        // Set per pool: true while scanning a pool that has no existing track rows (first scan).
        public bool SkipFindForCurrentPool { get; set; }

        // Files processed since the last flush; drives the periodic SaveChanges + ChangeTracker.Clear.
        public int FilesSinceFlush { get; set; }
    }
}