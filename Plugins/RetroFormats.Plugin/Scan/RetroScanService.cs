// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Microsoft.EntityFrameworkCore;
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
    IMemoryMessageBus messageBus,
    ILogger<RetroScanService> logger)
{
    public async Task ScanAllPoolsAsync(IProgress<int>? progress, CancellationToken ct)
    {
        using var scope = serviceScopeFactory.CreateScope();
        var mediaPoolRepository = scope.ServiceProvider.GetRequiredService<IMediaPoolRepository>();
        var context = scope.ServiceProvider.GetRequiredService<RetroContext>();

        var pools = await mediaPoolRepository.GetAllAsync();

        var total = pools
            .Where(p => Directory.Exists(p.RootPath))
            .Sum(p => Directory.EnumerateFiles(p.RootPath, "*", SearchOption.AllDirectories)
                .Count(f => registry.Extensions.Contains(Path.GetExtension(f).TrimStart('.'))));
        messageBus.Publish(new RetroScanStartedEvent(total));

        var existing = await context.Collections.ToListAsync(ct);
        var collectionCache = existing
            .GroupBy(c => (c.DirectoryPath, c.MediaPoolId))
            .ToDictionary(g => g.Key, g => g.First());

        var state = new ScanState(collectionCache, [], []);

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
            await ScanPoolAsync(context, pool, pool.RootPath, progress, ct, state);
        }

        await RemoveOrphanedTracksAsync(context, pools, ct);
        await RemoveOrphanedCollectionsAsync(context, state, ct);
        await context.SaveChangesAsync(ct);
    }

    private static async Task RemoveOrphanedTracksAsync(RetroContext context, List<MediaPool> pools,
        CancellationToken ct)
    {
        var poolLookup = pools.ToDictionary(p => p.Id);
        var allTracks = await context.Tracks.ToListAsync(ct);

        foreach (var track in allTracks)
        {
            if (!track.MediaPoolId.HasValue || !poolLookup.TryGetValue(track.MediaPoolId.Value, out var pool))
            {
                context.Tracks.Remove(track);
                continue;
            }

            var absolutePath = Path.GetFullPath(Path.Combine(pool.RootPath, track.FilePath));
            if (!File.Exists(absolutePath))
            {
                context.Tracks.Remove(track);
            }
        }
    }

    private static async Task RemoveOrphanedCollectionsAsync(RetroContext context, ScanState state,
        CancellationToken ct)
    {
        var orphaned = await context.Collections
            .Where(c => c.MediaPoolId.HasValue
                        && state.ScannedPoolIds.Contains(c.MediaPoolId.Value)
                        && !state.TouchedCollectionIds.Contains(c.Id))
            .ToListAsync(ct);
        context.Collections.RemoveRange(orphaned);
    }

    private async Task ScanPoolAsync(RetroContext context, MediaPool pool, string directory,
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
                await ScanFileAsync(context, pool, filePath, ct, state);
                progress?.Report(1);
                messageBus.Publish(new RetroFileScannedEvent());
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

            await ScanPoolAsync(context, pool, subDir, progress, ct, state);
        }
    }

    private async Task ScanFileAsync(RetroContext context, MediaPool pool, string absolutePath,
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
            var title = subsongCount > 1 ? agent.SubSongs?.GetSongTitle(i) : null;
            subsongNames[i] = !string.IsNullOrWhiteSpace(title) ? title
                : subsongCount > 1 ? $"Sub song {i + 1}" : baseName;
        }

        agent.CleanupPlayer();

        var relativePath = Path.GetRelativePath(pool.RootPath, absolutePath);
        var dateAdded = File.GetCreationTime(absolutePath);
        var collection = GetOrCreateCollection(context, pool, relativePath, state);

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

            var existing = await context.Tracks
                .FirstOrDefaultAsync(t => t.MediaPoolId == pool.Id && t.FilePath == relativePath && t.SubsongIndex == i,
                    ct);

            if (existing is null)
            {
                context.Tracks.Add(new RetroTrack(relativePath)
                {
                    Name = name,
                    Index = i + 1,
                    SubsongIndex = i,
                    Duration = duration,
                    MediaPoolId = pool.Id,
                    DateAdded = dateAdded,
                    CollectionId = collection.Id
                });
            }
            else
            {
                existing.Name = name;
                existing.Duration = duration;
                existing.MediaPoolId = pool.Id;
                existing.CollectionId = collection.Id;
            }
        }
    }

    private RetroCollection GetOrCreateCollection(RetroContext context, MediaPool pool,
        string relativePath, ScanState state)
    {
        var rawDir = Path.GetDirectoryName(relativePath) ?? string.Empty;
        var dirPath = rawDir.Replace('\\', '/');
        var key = (dirPath, (Guid?)pool.Id);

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
            context.Collections.Add(collection);
            state.CollectionCache[key] = collection;
            messageBus.Publish(new RetroCollectionFoundEvent());
        }

        state.TouchedCollectionIds.Add(collection.Id);
        return collection;
    }

    public async Task<List<RetroCollection>> LoadAllCollectionsAsync(IReadOnlyDictionary<Guid, MediaPool> pools,
        int minSubsongDurationSeconds = 0)
    {
        using var scope = serviceScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<RetroContext>();

        var collections = await context.Collections
            .Include(c => c.Tracks)
            .OrderBy(c => c.Name)
            .AsNoTracking()
            .ToListAsync();

        var minDuration = minSubsongDurationSeconds > 0
            ? TimeSpan.FromSeconds(minSubsongDurationSeconds)
            : TimeSpan.Zero;

        foreach (var collection in collections)
        {
            if (collection.MediaPoolId.HasValue && pools.TryGetValue(collection.MediaPoolId.Value, out var pool))
            {
                foreach (var track in collection.Tracks)
                {
                    track.FilePath = Path.Combine(pool.RootPath, track.FilePath);
                }
            }

            var ordered = collection.Tracks.OrderBy(t => t.Index).ThenBy(t => t.SubsongIndex);
            collection.Tracks = minDuration > TimeSpan.Zero
                ? [.. ordered.Where(t => t.Duration == TimeSpan.Zero || t.Duration >= minDuration)]
                : [.. ordered];
        }

        return collections;
    }

    private sealed class ScanState(
        Dictionary<(string DirPath, Guid? PoolId), RetroCollection> collectionCache,
        HashSet<Guid> touchedCollectionIds,
        HashSet<Guid> scannedPoolIds)
    {
        public Dictionary<(string DirPath, Guid? PoolId), RetroCollection> CollectionCache => collectionCache;
        public HashSet<Guid> TouchedCollectionIds => touchedCollectionIds;
        public HashSet<Guid> ScannedPoolIds => scannedPoolIds;
    }
}