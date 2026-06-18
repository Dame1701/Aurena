// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Runtime.CompilerServices;
using Aurena.Core;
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

    public async Task ScanAllPoolsAsync(IProgress<int>? progress, CancellationToken ct)
    {
        using var scope = serviceScopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<RetroRepository>();
        var context = scope.ServiceProvider.GetRequiredService<RetroContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork<RetroContext>>();

        // Bulk-ingest tuning: detect changes manually right before each flush rather than on every Add,
        // so a 58k-subsong scan doesn't re-scan a growing graph per entity.
        context.ChangeTracker.AutoDetectChangesEnabled = false;

        var pools = (await mediaPoolService.GetAllAsync()).ToList();

        var total = pools
            .Where(p => Directory.Exists(p.RootPath))
            .Sum(p => Directory.EnumerateFiles(p.RootPath, "*", SearchOption.AllDirectories)
                .Count(f => registry.Extensions.Contains(Path.GetExtension(f).TrimStart('.'))));
        messageBus.Publish(new RetroScanStartedEvent(total));

        var existing = await repo.GetAllCollectionsAsync(ct);
        var collectionCache = existing
            .GroupBy(c => (c.DirectoryPath, c.MediaPoolId))
            .ToDictionary(g => g.Key, g => g.First());

        // A pool with no track rows yet is a first scan, so we can skip the per-subsong existence
        // lookup for it entirely; pools that already have rows still need find-or-update.
        var poolsWithTracks = await repo.GetPoolIdsWithTracksAsync(ct);

        var state = new ScanState(collectionCache, context, unitOfWork);

        foreach (var pool in pools)
        {
            if (ct.IsCancellationRequested)
            {
                break;
            }

            if (!Directory.Exists(pool.RootPath))
            {
                logger.LogWarning("Media pool '{Name}': directory not found at '{Path}'", pool.Name, pool.RootPath);
                continue;
            }

            state.ScannedPoolIds.Add(pool.Id);
            state.SkipFindForCurrentPool = !poolsWithTracks.Contains(pool.Id);
            await ScanPoolAsync(repo, pool, pool.RootPath, progress, ct, state);
        }

        await RemoveOrphanedTracksAsync(repo, pools, ct);
        await RemoveOrphanedCollectionsAsync(repo, state, ct);
        context.ChangeTracker.DetectChanges();
        await unitOfWork.SaveChangesAsync(ct);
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

    private async Task ScanPoolAsync(RetroRepository repo, MediaPool pool, string directory,
        IProgress<int>? progress, CancellationToken ct, ScanState state)
    {
        foreach (var filePath in Directory.EnumerateFiles(directory))
        {
            if (ct.IsCancellationRequested)
            {
                return;
            }

            var ext = Path.GetExtension(filePath).TrimStart('.');
            if (!registry.Extensions.Contains(ext))
            {
                continue;
            }

            try
            {
                await ScanFileAsync(repo, pool, filePath, ct, state);
                progress?.Report(1);
                messageBus.Publish(new RetroFileScannedEvent());

                if (++state.FilesSinceFlush >= FlushInterval)
                {
                    await FlushAsync(state, ct);
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Retro scan failed for {FilePath}", filePath);
            }
        }

        foreach (var subDir in Directory.EnumerateDirectories(directory))
        {
            if (ct.IsCancellationRequested)
            {
                return;
            }

            await ScanPoolAsync(repo, pool, subDir, progress, ct, state);
        }
    }

    private async Task ScanFileAsync(RetroRepository repo, MediaPool pool, string absolutePath,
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
            messageBus.Publish(new RetroCollectionFoundEvent(collection.Name, pool.Name, dirPath));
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

        messageBus.Publish(new RetroCollectionUpdatedEvent(collection.Name, pool.Name, collection.DirectoryPath));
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