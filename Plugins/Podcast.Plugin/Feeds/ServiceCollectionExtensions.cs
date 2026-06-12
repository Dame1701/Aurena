// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace Podcast.Plugin.Feeds;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddFeedServices(this IServiceCollection services)
    {
        return services.AddSingleton<IPodcastFeedReader, RssPodcastFeedReader>();
    }
}