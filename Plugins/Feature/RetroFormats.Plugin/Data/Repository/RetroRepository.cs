// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Aurena.Core.Platforms;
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

    // One collection's slim loudness rows, for the analyse-this-collection action. Same projection and no
    // tracking as the pool-scoped read, filtered to the collection the user picked instead of whole pools.
    public Task<List<RetroLoudnessTrack>> GetLoudnessTracksInCollectionAsync(
        RetroCollectionId collectionId, CancellationToken ct = default)
        => LoudnessTracks(context.Tracks.Where(t => t.CollectionId == collectionId)).ToListAsync(ct);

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
            .Select(t => new RetroLoudnessTrack(t.Id, t.MediaPoolId, t.FilePath, t.Duration, t.SubsongIndex));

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

        // The distinct machines each collection spans, for the artwork tiling. Read once as (collection,
        // platform) distinct pairs and grouped in memory — the same cheap pre-pass shape the filtered count
        // below uses — rather than a correlated per-collection subquery on every row.
        var platformsByCollection = await LoadDistinctPlatformsByCollectionAsync(ct);

        // The distinct chiptune formats each collection contains, for the grid's format filter. Same pre-pass
        // shape as platforms, but the format is the file extension (not a column), so it folds in memory.
        var formatsByCollection = await LoadDistinctFormatsByCollectionAsync(ct);

        if (minDurationSeconds <= 0)
        {
            var summaries = query
                .Select(c => new
                {
                    c.Id,
                    c.Name,
                    c.CustomName,
                    c.CustomArtist,
                    c.CustomYear,
                    c.DirectoryPath,
                    c.MediaPoolId,
                    TrackCount = c.Tracks.Count
                })
                .AsAsyncEnumerable();
            await foreach (var c in summaries.WithCancellation(ct))
            {
                yield return new RetroCollectionSummary(
                    c.Id, c.Name, c.CustomName, c.CustomArtist, c.CustomYear, c.DirectoryPath,
                    c.MediaPoolId, c.TrackCount, PlatformsFor(platformsByCollection, c.Id),
                    FormatsFor(formatsByCollection, c.Id));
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
                c.MediaPoolId, filteredCounts.GetValueOrDefault(c.Id),
                PlatformsFor(platformsByCollection, c.Id),
                FormatsFor(formatsByCollection, c.Id));
        }
    }

    // (collection → its distinct machines), art-less machines included; the artwork layer filters those.
    // Ordered by enum value for a deterministic tile order. A collection with no tracks is simply absent.
    private async Task<Dictionary<RetroCollectionId, ImmutableArray<ComputerPlatform>>>
        LoadDistinctPlatformsByCollectionAsync(CancellationToken ct)
    {
        var pairs = await context.Tracks
            .AsNoTracking()
            .Where(t => t.CollectionId != null)
            .Select(t => new
            {
                CollectionId = t.CollectionId!.Value,
                t.Platform
            })
            .Distinct()
            .ToListAsync(ct);

        return pairs
            .GroupBy(p => p.CollectionId)
            .ToDictionary(
                g => g.Key,
                g => g.Select(p => p.Platform).OrderBy(p => (int)p).ToImmutableArray());
    }

    private static ImmutableArray<ComputerPlatform> PlatformsFor(
        Dictionary<RetroCollectionId, ImmutableArray<ComputerPlatform>> byCollection, RetroCollectionId id)
        => byCollection.TryGetValue(id, out var platforms) ? platforms : [];

    // (collection → its distinct chiptune formats), for the grid's format filter facets. The format is the
    // file extension (or "BEEPER"), not a column, so — unlike platforms — DISTINCT can't collapse it in SQL;
    // this reads one (collection, isBeeper, path) row per file and folds to distinct labels in memory, the
    // same all-rows shape the duration pre-pass uses. Ordered by label for a stable facet order.
    private async Task<Dictionary<RetroCollectionId, ImmutableArray<string>>>
        LoadDistinctFormatsByCollectionAsync(CancellationToken ct)
    {
        var rows = await context.Tracks
            .AsNoTracking()
            .Where(t => t.CollectionId != null)
            .Select(t => new
            {
                CollectionId = t.CollectionId!.Value,
                t.IsBeeper,
                t.FilePath
            })
            .ToListAsync(ct);

        return rows
            .GroupBy(r => r.CollectionId)
            .ToDictionary(
                g => g.Key,
                g => g.Select(r => RetroFormatLabel.For(r.IsBeeper, r.FilePath))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                    .ToImmutableArray());
    }

    private static ImmutableArray<string> FormatsFor(
        Dictionary<RetroCollectionId, ImmutableArray<string>> byCollection, RetroCollectionId id)
        => byCollection.TryGetValue(id, out var formats) ? formats : [];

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

        var platformsByCollection = await LoadDistinctPlatformsByCollectionAsync(ct);
        var formatsByCollection = await LoadDistinctFormatsByCollectionAsync(ct);

        var rows = await context.Collections
            .AsNoTracking()
            .Where(c => ids.Contains(c.Id))
            .Select(c => new
            {
                c.Id,
                c.Name,
                c.CustomName,
                c.CustomArtist,
                c.CustomYear,
                c.DirectoryPath,
                c.MediaPoolId,
                TrackCount = c.Tracks.Count
            })
            .ToListAsync(ct);

        return rows
            .Select(c => new RetroCollectionSummary(
                c.Id, c.Name, c.CustomName, c.CustomArtist, c.CustomYear, c.DirectoryPath,
                c.MediaPoolId, c.TrackCount, PlatformsFor(platformsByCollection, c.Id),
                FormatsFor(formatsByCollection, c.Id)))
            .ToList();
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

    // Stages the removal of a single collection and every subsong it holds, returning the removed track ids
    // (so the caller can drop them from the search index and notify playlists). Unlike the album equivalent
    // the collection→track relationship is DeleteBehavior.SetNull, so the tracks are removed explicitly here
    // rather than left to a cascade — otherwise they would survive as orphaned rows with a null CollectionId.
    // Staged only; the caller commits via IUnitOfWork<RetroContext>.
    public async Task<IReadOnlyList<TrackId>> DeleteCollectionAsync(
        RetroCollectionId id, CancellationToken ct = default)
    {
        var collection = await context.Collections
            .Include(c => c.Tracks)
            .FirstOrDefaultAsync(c => c.Id == id, ct);
        if (collection is null)
        {
            return [];
        }

        var removedTrackIds = collection.Tracks.ConvertAll(t => t.Id);
        context.Tracks.RemoveRange(collection.Tracks);
        context.Collections.Remove(collection);
        return removedTrackIds;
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

    // Re-stamps the machine on tracks whose format has since gained a ComputerPlatform member — a SAP file
    // scanned before ASAP mapped to the Atari 800 sits in the DB as Unknown, and the signature skip would
    // preserve that forever (the file is untouched, so a rescan never re-parses it). Only Unknown rows are
    // considered, and only those the resolver now maps to a concrete machine are written; genuinely
    // machine-less formats (trackers, softsynths) recompute to Unknown and are left alone, so this is
    // idempotent and self-limiting — once re-stamped a row is no longer Unknown. resolvePlatform maps a
    // file path to its machine (RetroAgentRegistry.PlatformForExtension), kept out of the repository so the
    // data layer stays free of the agent registry. Returns the number of rows changed.
    public async Task<int> RestampResolvablePlatformsAsync(
        Func<string, ComputerPlatform> resolvePlatform, CancellationToken ct = default)
    {
        var unknown = await context.Tracks
            .Where(t => t.Platform == ComputerPlatform.Unknown)
            .Select(t => new
            {
                t.Id,
                t.FilePath
            })
            .ToListAsync(ct);

        // Group the ids by the machine they now resolve to, skipping the ones still machine-less, so each
        // concrete platform is a single set-based UPDATE rather than a row-by-row write.
        var idsByPlatform = unknown
            .Select(t => new
            {
                t.Id,
                Platform = resolvePlatform(t.FilePath)
            })
            .Where(t => t.Platform != ComputerPlatform.Unknown)
            .GroupBy(t => t.Platform, t => t.Id);

        var restamped = 0;
        foreach (var group in idsByPlatform)
        {
            var ids = group.ToList();
            var platform = group.Key;
            restamped += await context.Tracks
                .Where(t => ids.Contains(t.Id))
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.Platform, platform), ct);
        }

        return restamped;
    }

    // Corrects rows that contradict the beeper invariant: a pure ZX Spectrum 1-bit beeper tune drives hardware
    // the Amstrad CPC lacks, so a beeper subsong is always Spectrum, never CPC (see AyMachineDetector). Older
    // detection tagged a few (Manic Miner) as Amstrad, and the signature skip never re-parses the untouched
    // file — so move any beeper row still stamped Amstrad to the Spectrum directly. Returns the rows changed.
    public Task<int> CorrectBeeperMachinesAsync(CancellationToken ct = default)
        => context.Tracks
            .Where(t => t.IsBeeper && t.Platform == ComputerPlatform.AmstradCpc)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.Platform, ComputerPlatform.ZxSpectrum), ct);
}