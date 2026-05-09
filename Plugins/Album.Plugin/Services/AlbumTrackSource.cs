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

namespace Album.Plugin.Services;

public class AlbumTrackSource : ITrackSource
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ITrackStore _trackStore;

    public AlbumTrackSource(IServiceScopeFactory scopeFactory, ITrackStore trackStore)
    {
        _scopeFactory = scopeFactory;
        _trackStore = trackStore;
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

        if (track is not null && !Path.IsPathRooted(track.FilePath))
        {
            var resolved = _trackStore.ResolveTrackFilePath(id);
            if (resolved is not null)
            {
                track.FilePath = resolved;
            }
        }

        return track;
    }
}