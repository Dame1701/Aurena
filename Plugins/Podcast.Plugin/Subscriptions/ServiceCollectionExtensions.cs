// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Podcast.Plugin.Subscriptions;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSubscriptionServices(this IServiceCollection services)
    {
        return services
            .AddSingleton<ITrackSource, PodcastTrackSource>()
            .AddSingleton<PodcastLibrary>()
            .AddHostedService(sp => sp.GetRequiredService<PodcastLibrary>());
    }
}