// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace Podcast.Plugin.Download;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddDownloadServices(this IServiceCollection services)
    {
        return services.AddSingleton<IEpisodeDownloadService, EpisodeDownloadService>();
    }
}