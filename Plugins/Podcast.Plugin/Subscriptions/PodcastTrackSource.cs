// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Abstractions;
using Audora.Core.TypedIds;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Podcast.Plugin.Data.Repository;
using Podcast.Plugin.Models;

namespace Podcast.Plugin.Subscriptions;

internal sealed class PodcastTrackSource : ITrackSource
{
    private readonly IServiceScopeFactory _scopeFactory;

    public PodcastTrackSource(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public string SourceId => "podcast";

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
