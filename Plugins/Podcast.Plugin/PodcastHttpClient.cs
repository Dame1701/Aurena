// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace Podcast.Plugin;

internal static class PodcastHttpClient
{
    public const string Name = "podcast";

    private const string UserAgent = "Audora/1.0 (+https://github.com/audora)";

    public static IServiceCollection AddPodcastHttpClient(this IServiceCollection services)
    {
        services.AddHttpClient(Name, client =>
        {
            client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
            client.Timeout = TimeSpan.FromSeconds(30);
        });

        return services;
    }
}