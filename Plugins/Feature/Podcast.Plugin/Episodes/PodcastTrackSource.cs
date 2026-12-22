// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Podcast.Plugin.Data.Models;
using Podcast.Plugin.Data.Repository;

namespace Podcast.Plugin.Episodes;

internal sealed class PodcastTrackSource(IServiceScopeFactory scopeFactory) : ITrackSource
{

    public SourceId SourceId => PodcastEpisode.Source;

    public async Task<ITrack?> ResolveAsync(string trackId)
    {
        if (!TrackId.TryParse(trackId, out var id))
        {
            return null;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<PodcastContext>();

        return await context.Set<PodcastEpisode>()
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == id);
    }
}