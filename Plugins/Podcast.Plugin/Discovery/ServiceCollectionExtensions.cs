// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Services.RateLimiting;
using Microsoft.Extensions.DependencyInjection;

namespace Podcast.Plugin.Discovery;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddDiscoveryServices(this IServiceCollection services)
    {
        // iTunes shares its limiter with Album artwork's iTunes calls (same host); Podcast Index is light.
        services.AddRateLimiter(WellKnownRateLimits.ITunes);
        services.AddRateLimiter(WellKnownRateLimits.PodcastIndex);

        return services
            .AddSingleton<IPodcastDirectory, ITunesSearchDirectory>()
            .AddSingleton<IPodcastDirectory, PodcastIndexDirectory>()
            .AddSingleton<IPodcastSearch, PodcastSearch>()
            .AddSingleton<PodcastSearchResultsViewModel>();
    }
}