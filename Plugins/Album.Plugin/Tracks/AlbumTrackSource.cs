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
        if (!TrackId.TryParse(trackId, out var id))
        {
            return null;
        }

        await using var scope = _scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AlbumContext>();

        // Join the parent album (+artist) in one query so the resolved track carries its album/artist for
        // display (IDescribedTrack). Read live, so a renamed album/artist shows correctly on next resolve.
        var row = await (
                from t in context.Set<AlbumTrack>().AsNoTracking()
                where t.Id == id
                join a in context.Set<Models.Album>().AsNoTracking() on t.AlbumId equals a.Id into albums
                from a in albums.DefaultIfEmpty()
                select new
                {
                    Track = t,
                    AlbumName = a != null ? a.Name : string.Empty,
                    ArtistName = a != null && a.ArtistRef != null ? a.ArtistRef.Name : string.Empty
                })
            .FirstOrDefaultAsync();

        if (row is null)
        {
            return null;
        }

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

        return track;
    }
}