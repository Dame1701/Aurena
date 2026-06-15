// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Data.Models;
using Album.Plugin.Data.Repository;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Tracks;

internal class AlbumTrackSource : ITrackSource
{
    // SQLite caps host parameters (~999), so a many-id resolve queries in chunks rather than one IN list.
    private const int ResolveChunkSize = 500;

    private readonly IMediaPoolService _mediaPoolService;
    private readonly IServiceScopeFactory _scopeFactory;

    public AlbumTrackSource(IServiceScopeFactory scopeFactory, IMediaPoolService mediaPoolService)
    {
        _scopeFactory = scopeFactory;
        _mediaPoolService = mediaPoolService;
    }

    public string SourceId => "album";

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
        var ids = new List<TrackId>(trackIds.Count);
        foreach (var raw in trackIds)
        {
            if (TrackId.TryParse(raw, out var id))
            {
                ids.Add(id);
            }
        }

        if (ids.Count == 0)
        {
            return [];
        }

        await using var scope = _scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AlbumContext>();

        var resolved = new List<ITrack>(ids.Count);
        foreach (var chunk in ids.Chunk(ResolveChunkSize))
        {
            var rows = await (
                    from t in context.Set<AlbumTrack>().AsNoTracking()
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
                var track = row.Track;
                track.AlbumName = row.AlbumName;
                track.ArtistName = row.ArtistName;

                // Resolve the pool-relative path to absolute via the track's own MediaPoolId. Works for any
                // track regardless of whether its album has been hydrated/opened (the old route through
                // ITrackStore only resolved albums already in the hydration index).
                if (!Path.IsPathRooted(track.FilePath))
                {
                    track.FilePath = _mediaPoolService.ResolvePath(track);
                }

                resolved.Add(track);
            }
        }

        return resolved;
    }
}