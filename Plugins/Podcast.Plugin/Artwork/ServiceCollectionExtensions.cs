// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace Podcast.Plugin.Artwork;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddArtworkServices(this IServiceCollection services)
    {
        return services.AddSingleton<IPodcastArtworkCache, PodcastArtworkCache>();
    }
}