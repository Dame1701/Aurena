// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace Podcast.Plugin.Discovery;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddDiscoveryServices(this IServiceCollection services)
    {
        return services
            .AddSingleton<IPodcastDirectory, ITunesSearchDirectory>()
            .AddSingleton<IPodcastDirectory, PodcastIndexDirectory>()
            .AddSingleton<IPodcastSearch, PodcastSearch>();
    }
}