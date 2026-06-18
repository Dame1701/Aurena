// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Podcast.Plugin.Episodes;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddEpisodeServices(this IServiceCollection services)
    {
        return services
            .AddSingleton<ITrackSource, PodcastTrackSource>()
            .AddSingleton<PodcastDetailsViewModel>();
    }
}
