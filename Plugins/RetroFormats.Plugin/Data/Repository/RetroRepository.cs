// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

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
    {
        return context.Collections.AsNoTracking().ToListAsync(ct);
    }

    public Task<List<RetroTrack>> GetAllTracksAsync(CancellationToken ct = default)
    {
        return context.Tracks.ToListAsync(ct);
    }

    // Read-only snapshot for the library view: every collection with its tracks, ordered by name.
    public Task<List<RetroCollection>> GetCollectionsWithTracksAsync(CancellationToken ct = default)
    {
        return context.Collections
            .Include(c => c.Tracks)
            .OrderBy(c => c.Name)
            .AsNoTracking()
            .ToListAsync(ct);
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
    {
        return context.Collections.FindAsync(id);
    }

    public ValueTask<RetroTrack?> FindTrackByIdAsync(TrackId id)
    {
        return context.Tracks.FindAsync(id);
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
}
