// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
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
internal sealed class RetroTrackSource(IServiceScopeFactory scopeFactory, IMediaPoolService mediaPoolService) : ITrackSource
{
    // SQLite caps host parameters (~999), so an id-only existence check queries in chunks, not one IN list.
    private const int ExistenceChunkSize = 500;

    public SourceId SourceId => RetroTrack.Source;

    public async Task<ITrack?> ResolveAsync(string trackId)
    {
        if (!TrackId.TryParse(trackId, out var id))
        {
            return null;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<RetroContext>();

        var track = await context.Set<RetroTrack>()
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == id);

        if (track is not null)
        {
            // The canonical resolver now that RetroTrack is an IFileTrack: it maps the pool itself, and
            // ToAbsolutePath leaves an already-rooted path alone, so the hand-rolled pool lookup and
            // is-it-relative check this replaced are both redundant.
            track.FilePath = mediaPoolService.ResolvePath(track);
        }

        return track;
    }

    // Id-only existence check for the metadata sweep — no path resolution or hydration, so testing a large
    // subsong library's ids stays a few chunked id queries.
    public async Task<IReadOnlySet<string>> FilterExistingAsync(
        IReadOnlyList<string> trackIds, CancellationToken cancellationToken = default)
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
            return new HashSet<string>();
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<RetroContext>();

        var existing = new HashSet<string>(ids.Count);
        foreach (var chunk in ids.Chunk(ExistenceChunkSize))
        {
            var found = await context.Set<RetroTrack>().AsNoTracking()
                .Where(t => chunk.Contains(t.Id)).Select(t => t.Id).ToListAsync(cancellationToken);
            foreach (var id in found)
            {
                existing.Add(id.ToString());
            }
        }

        return existing;
    }
}