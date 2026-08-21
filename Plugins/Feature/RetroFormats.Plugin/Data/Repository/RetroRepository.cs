// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Runtime.CompilerServices;
using Aurena.Core.TypedIds;
using Microsoft.EntityFrameworkCore;
using RetroFormats.Plugin.Data.Models;

namespace RetroFormats.Plugin.Data.Repository;

// Write methods stage; caller commits via IUnitOfWork<RetroContext>.
internal sealed class RetroRepository(RetroContext context)
{
    // Read-only dedup snapshot for the scan: matched collections are reused by id value, never written
    // back through these instances (orphan removal runs its own tracked query), so don't track them.
    public Task<List<RetroCollection>> GetAllCollectionsAsync(CancellationToken ct = default)
        => context.Collections.AsNoTracking().ToListAsync(ct);

    // Tracked fetch of a bounded id set, for staging deletions (the orphan prune). Tracked — unlike the
    // AsNoTracking GetTracksByIdsAsync used for read-only search hydration — because the caller removes them.
    public async Task<List<RetroTrack>> GetTracksByIdsTrackedAsync(
        IReadOnlyCollection<TrackId> ids, CancellationToken ct = default)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        return await context.Tracks.Where(t => ids.Contains(t.Id)).ToListAsync(ct);
    }

    // Slim, pool-scoped projection for the deep-loudness enumeration: only the columns grouping needs, only the
    // requested pools, no change tracking. Lets a resume/re-scan read the analysed pools' few thousand rows
    // instead of materialising the whole library's track entities (see RetroLoudnessTrack). An empty pool set
    // yields nothing — no pool means nothing to analyse.
    public Task<List<RetroLoudnessTrack>> GetLoudnessTracksInPoolsAsync(
        IReadOnlySet<MediaPoolId> pools, CancellationToken ct = default)
        => LoudnessTracks(context.Tracks
                .Where(t => t.MediaPoolId != null && pools.Contains(t.MediaPoolId.Value)))
            .ToListAsync(ct);

    // The whole library's slim loudness rows, for the library-wide sweep (which names no pool). Same projection
    // and no tracking as the pool-scoped read — just no pool filter.
    public Task<List<RetroLoudnessTrack>> GetAllLoudnessTracksAsync(CancellationToken ct = default)
        => LoudnessTracks(context.Tracks).ToListAsync(ct);

    // One scan signature per distinct module in the given pools, for the walk's skip-unchanged check. All of a
    // module's subsongs carry identical values, so DISTINCT collapses them to one row per file in SQL rather
    // than transferring every subsong. No tracking — this only decides whether to re-parse.
    public async Task<List<RetroFileSignature>> GetFileSignaturesInPoolsAsync(
        IReadOnlySet<MediaPoolId> pools, CancellationToken ct = default)
    {
        if (pools.Count == 0)
        {
            return [];
        }

        return await context.Tracks.AsNoTracking()
            .Where(t => t.MediaPoolId != null && pools.Contains(t.MediaPoolId.Value))
            .Select(t => new RetroFileSignature(
                t.MediaPoolId!.Value, t.FilePath, t.FileModifiedTicks, t.FileSizeBytes, t.CollectionId))
            .Distinct()
            .ToListAsync(ct);
    }

    private static IQueryable<RetroLoudnessTrack> LoudnessTracks(IQueryable<RetroTrack> tracks)
        => tracks.AsNoTracking()
            .Select(t => new RetroLoudnessTrack(t.Id, t.MediaPoolId, t.FilePath, t.Duration));

    // Pools that already have at least one track row. A pool absent here is being scanned for the first
    // time, so the scan can skip the per-subsong existence lookup entirely (there is nothing to find).
    public async Task<HashSet<MediaPoolId>> GetPoolIdsWithTracksAsync(CancellationToken ct = default)
    {
        var ids = await context.Tracks
            .AsNoTracking()
            .Where(t => t.MediaPoolId != null)
            .Select(t => t.MediaPoolId!.Value)
            .Distinct()
            .ToListAsync(ct);
        return ids.ToHashSet();
    }

    // Streams track-less grid summaries ordered for the library view (Name then Id, stable). The
    // per-tile TrackCount matches the min-duration filter the open path applies, so the grid never
    // has to hold a single RetroTrack. When no filter is active that count is a correlated DB COUNT;
    // when one is active, TimeSpan range can't be compared in SQLite (durations are stored as TEXT),
    // so we pull only (collectionId, duration) pairs — far cheaper than whole track entities — and
    // aggregate the filtered counts in memory once, transiently.
    public async IAsyncEnumerable<RetroCollectionSummary> GetAllCollectionSummariesAsyncEnumerable(
        int minDurationSeconds, [EnumeratorCancellation] CancellationToken ct = default)
    {
        var query = context.Collections
            .AsNoTracking()
            .OrderBy(c => c.Name)
            .ThenBy(c => c.Id);

        if (minDurationSeconds <= 0)
        {
            var summaries = query
                .Select(c => new RetroCollectionSummary(
                    c.Id, c.Name, c.CustomName, c.CustomArtist, c.CustomYear, c.DirectoryPath,
                    c.MediaPoolId, c.Tracks.Count))
                .AsAsyncEnumerable();
            await foreach (var summary in summaries.WithCancellation(ct))
            {
                yield return summary;
            }

            yield break;
        }

        var minDuration = TimeSpan.FromSeconds(minDurationSeconds);
        var pairs = await context.Tracks
            .AsNoTracking()
            .Where(t => t.CollectionId != null)
            .Select(t => new
            {
                t.CollectionId,
                t.Duration
            })
            .ToListAsync(ct);
        var filteredCounts = pairs
            .Where(p => p.Duration == TimeSpan.Zero || p.Duration >= minDuration)
            .GroupBy(p => p.CollectionId!.Value)
            .ToDictionary(g => g.Key, g => g.Count());

        var rows = query
            .Select(c => new
            {
                c.Id,
                c.Name,
                c.CustomName,
                c.CustomArtist,
                c.CustomYear,
                c.DirectoryPath,
                c.MediaPoolId
            })
            .AsAsyncEnumerable();
        await foreach (var c in rows.WithCancellation(ct))
        {
            yield return new RetroCollectionSummary(
                c.Id, c.Name, c.CustomName, c.CustomArtist, c.CustomYear, c.DirectoryPath,
                c.MediaPoolId, filteredCounts.GetValueOrDefault(c.Id));
        }
    }

    // Cheap id projection driving the resumable search-index build (mirror of GetAllAlbumIdsAsync).
    public Task<List<RetroCollectionId>> GetAllCollectionIdsAsync(CancellationToken ct = default)
    {
        return context.Collections
            .AsNoTracking()
            .Select(c => c.Id)
            .ToListAsync(ct);
    }

    // Track-less summaries for a bounded set of ids — used to turn search hits back into grid summaries
    // (the search service stays self-contained and never reaches into the grid VM's resident set).
    public async Task<List<RetroCollectionSummary>> GetCollectionSummariesByIdsAsync(
        IReadOnlyCollection<RetroCollectionId> ids, CancellationToken ct = default)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        return await context.Collections
            .AsNoTracking()
            .Where(c => ids.Contains(c.Id))
            .Select(c => new RetroCollectionSummary(
                c.Id, c.Name, c.CustomName, c.CustomArtist, c.CustomYear, c.DirectoryPath,
                c.MediaPoolId, c.Tracks.Count))
            .ToListAsync(ct);
    }

    // A batch of collections hydrated with their tracks for the search-index build — one query per
    // chunk instead of one per collection. Untracked: the build only reads them.
    public async Task<List<RetroCollection>> GetCollectionsWithTracksByIdsAsync(
        IReadOnlyCollection<RetroCollectionId> ids, CancellationToken ct = default)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        return await context.Collections
            .Include(c => c.Tracks)
            .AsNoTracking()
            .Where(c => ids.Contains(c.Id))
            .ToListAsync(ct);
    }

    // The single collection hydrated with its tracks when it's opened.
    public Task<RetroCollection?> GetCollectionWithTracksAsync(RetroCollectionId id,
        CancellationToken ct = default)
    {
        return context.Collections
            .Include(c => c.Tracks)
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id, ct);
    }

    // Collections in a scanned pool that the current scan never touched — i.e. gone from disk.
    public Task<List<RetroCollection>> GetOrphanedCollectionsAsync(
        IReadOnlySet<MediaPoolId> scannedPoolIds, IReadOnlySet<RetroCollectionId> touchedCollectionIds,
        CancellationToken ct = default)
    {
        return context.Collections
            .Where(c => c.MediaPoolId.HasValue
                        && scannedPoolIds.Contains(c.MediaPoolId.Value)
                        && !touchedCollectionIds.Contains(c.Id))
            .ToListAsync(ct);
    }

    public Task<RetroTrack?> FindTrackAsync(MediaPoolId poolId, string relativePath, int subsongIndex,
        CancellationToken ct = default)
    {
        return context.Tracks.FirstOrDefaultAsync(
            t => t.MediaPoolId == poolId && t.FilePath == relativePath && t.SubsongIndex == subsongIndex, ct);
    }

    public ValueTask<RetroCollection?> FindCollectionAsync(RetroCollectionId id)
        => context.Collections.FindAsync(id);

    public ValueTask<RetroTrack?> FindTrackByIdAsync(TrackId id)
        => context.Tracks.FindAsync(id);

    // Bounded fetch of matched subsong rows for search results (paired with their collection summary).
    public async Task<List<RetroTrack>> GetTracksByIdsAsync(IReadOnlyCollection<TrackId> ids,
        CancellationToken ct = default)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        return await context.Tracks
            .AsNoTracking()
            .Where(t => ids.Contains(t.Id))
            .ToListAsync(ct);
    }

    public void AddTrack(RetroTrack track)
    {
        context.Tracks.Add(track);
    }

    public void RemoveTrack(RetroTrack track)
    {
        context.Tracks.Remove(track);
    }

    public void AddCollection(RetroCollection collection)
    {
        context.Collections.Add(collection);
    }

    public void RemoveCollections(IEnumerable<RetroCollection> collections)
    {
        context.Collections.RemoveRange(collections);
    }

    // How many tracks a pool holds — the count the media-pool delete confirmation totals. A server COUNT.
    public Task<int> CountTracksInPoolAsync(MediaPoolId poolId, CancellationToken ct = default)
        => context.Tracks.CountAsync(t => t.MediaPoolId == poolId, ct);

    // The track + collection ids a pool holds, so the caller can drop them from the search index after
    // RemovePoolAsync deletes their rows.
    public async Task<(List<TrackId> TrackIds, List<RetroCollectionId> CollectionIds)> GetPoolContentIdsAsync(
        MediaPoolId poolId, CancellationToken ct = default)
    {
        var trackIds = await context.Tracks
            .Where(t => t.MediaPoolId == poolId).Select(t => t.Id).ToListAsync(ct);
        var collectionIds = await context.Collections
            .Where(c => c.MediaPoolId == poolId).Select(c => c.Id).ToListAsync(ct);
        return (trackIds, collectionIds);
    }

    // Hard-deletes every track and collection in a pool in two set-based statements — a pool can hold a
    // hundred thousand subsongs, so this deliberately breaks the repo's stage-only convention: materialising
    // and change-tracking that many rows just to remove them is untenable, and a whole-pool purge has no
    // per-row logic to unit-test around. Tracks first, then their (now-childless) collections.
    public async Task RemovePoolAsync(MediaPoolId poolId, CancellationToken ct = default)
    {
        await context.Tracks.Where(t => t.MediaPoolId == poolId).ExecuteDeleteAsync(ct);
        await context.Collections.Where(c => c.MediaPoolId == poolId).ExecuteDeleteAsync(ct);
    }
}