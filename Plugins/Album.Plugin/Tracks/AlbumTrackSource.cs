// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Data.Models;
using Album.Plugin.Data.Repository;
using Audora.Core;
using Audora.Core.Abstractions;
using Audora.Core.TypedIds;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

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

        var track = await context.Set<AlbumTrack>()
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == id);

        // Resolve the pool-relative path to absolute via the track's own MediaPoolId. Works for any
        // track regardless of whether its album has been hydrated/opened (the old route through
        // ITrackStore only resolved albums already in the hydration index).
        if (track is not null && !Path.IsPathRooted(track.FilePath))
        {
            track.FilePath = _mediaPoolService.ResolvePath(track);
        }

        return track;
    }
}