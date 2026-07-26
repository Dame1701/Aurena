// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Data.Repository;

namespace RetroFormats.Plugin.Library;

// Resolves a "retro" playlist track back to a playable RetroTrack: loads the row by id and rebases its
// pool-relative FilePath to an absolute path (the engine plays FilePath directly), mirroring the scan
// load path. Without this, retro tracks dropped into a playlist would not survive a reload.
internal sealed class RetroTrackSource : ITrackSource
{
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IServiceScopeFactory _scopeFactory;

    public RetroTrackSource(IServiceScopeFactory scopeFactory, IMediaPoolService mediaPoolService)
    {
        _scopeFactory = scopeFactory;
        _mediaPoolService = mediaPoolService;
    }

    public SourceId SourceId => RetroTrack.Source;

    public async Task<ITrack?> ResolveAsync(string trackId)
    {
        if (!TrackId.TryParse(trackId, out var id))
        {
            return null;
        }

        await using var scope = _scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<RetroContext>();

        var track = await context.Set<RetroTrack>()
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == id);

        if (track is not null)
        {
            // The canonical resolver now that RetroTrack is an IFileTrack: it maps the pool itself, and
            // ToAbsolutePath leaves an already-rooted path alone, so the hand-rolled pool lookup and
            // is-it-relative check this replaced are both redundant.
            track.FilePath = _mediaPoolService.ResolvePath(track);
        }

        return track;
    }
}