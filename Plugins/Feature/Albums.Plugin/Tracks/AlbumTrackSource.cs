// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Repository;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Tracks;

internal sealed class AlbumTrackSource(IServiceScopeFactory scopeFactory, IMediaPoolService mediaPoolService) : ITrackSource
{
    // SQLite caps host parameters (~999), so a many-id resolve queries in chunks rather than one IN list.
    private const int ResolveChunkSize = 500;

    public SourceId SourceId => AlbumFacetMapper.Source;

    public async Task<ITrack?> ResolveAsync(string trackId)
    {
        var resolved = await ResolveManyAsync([trackId]);
        return resolved.Count > 0 ? resolved[0] : null;
    }

    // Resolves a whole batch of track ids in one (chunked) query so building a large playlist costs a
    // handful of round trips instead of one per track. Mirrors the single-id projection: each track joins
    // its parent album (+artist) so it carries its album/artist for display (IDescribedTrack), read live so
    // a renamed album/artist shows correctly on the next resolve.
    public async Task<IReadOnlyList<ITrack>> ResolveManyAsync(IReadOnlyList<string> trackIds)
    {
        var ids = ParseIds(trackIds);
        if (ids.Count == 0)
        {
            return [];
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AlbumContext>();

        var resolved = new List<ITrack>(ids.Count);
        foreach (var chunk in ids.Chunk(ResolveChunkSize))
        {
            var rows = await (
                    from t in context.Set<Models.AlbumTrack>().AsNoTracking()
                    where chunk.Contains(t.Id)
                    join a in context.Set<Models.Album>().AsNoTracking() on t.AlbumId equals a.Id into albums
                    from a in albums.DefaultIfEmpty()
                    select new
                    {
                        Track = t,
                        AlbumName = a != null ? a.Name : string.Empty,
                        ArtistName = a != null && a.ArtistRef != null ? a.ArtistRef.Name : string.Empty
                    })
                .ToListAsync();

            foreach (var row in rows)
            {
                // Resolve the pool-relative path to absolute via the track's own MediaPoolId. Works for any
                // track regardless of whether its album has been hydrated/opened (the old route through
                // ITrackStore only resolved albums already in the hydration index).
                var filePath = Path.IsPathRooted(row.Track.FilePath)
                    ? row.Track.FilePath
                    : mediaPoolService.ResolvePath(row.Track);

                resolved.Add(row.Track.Resolved(row.AlbumName, row.ArtistName, filePath));
            }
        }

        return resolved;
    }

    // Id-only existence check for the metadata sweep — no album/artist join, no path resolution, no track
    // hydration, so testing a large loudness table's ids stays a few chunked COUNT-style queries.
    public async Task<IReadOnlySet<string>> FilterExistingAsync(
        IReadOnlyList<string> trackIds, CancellationToken cancellationToken = default)
    {
        var ids = ParseIds(trackIds);
        if (ids.Count == 0)
        {
            return new HashSet<string>();
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AlbumContext>();

        var existing = new HashSet<string>(ids.Count);
        foreach (var chunk in ids.Chunk(ResolveChunkSize))
        {
            var found = await context.Set<Models.AlbumTrack>().AsNoTracking()
                .Where(t => chunk.Contains(t.Id)).Select(t => t.Id).ToListAsync(cancellationToken);
            foreach (var id in found)
            {
                existing.Add(id.ToString());
            }
        }

        return existing;
    }

    // Ids that do not parse cannot name a track, so they are dropped rather than failing the batch.
    private static List<TrackId> ParseIds(IReadOnlyList<string> trackIds)
    {
        var ids = new List<TrackId>(trackIds.Count);
        foreach (var raw in trackIds)
        {
            if (TrackId.TryParse(raw, out var id))
            {
                ids.Add(id);
            }
        }

        return ids;
    }
}
