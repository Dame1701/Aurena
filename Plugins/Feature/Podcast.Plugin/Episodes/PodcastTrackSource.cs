// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Podcast.Plugin.Data.Models;
using Podcast.Plugin.Data.Repository;

namespace Podcast.Plugin.Episodes;

internal sealed class PodcastTrackSource : ITrackSource
{
    private readonly IServiceScopeFactory _scopeFactory;

    public PodcastTrackSource(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public SourceId SourceId => PodcastEpisode.Source;

    public async Task<ITrack?> ResolveAsync(string trackId)
    {
        if (!TrackId.TryParse(trackId, out var id))
        {
            return null;
        }

        await using var scope = _scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<PodcastContext>();

        return await context.Set<PodcastEpisode>()
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == id);
    }
}