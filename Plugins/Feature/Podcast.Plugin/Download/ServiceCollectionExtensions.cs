// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Microsoft.Extensions.DependencyInjection;

namespace Podcast.Plugin.Download;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddDownloadServices(this IServiceCollection services)
        => services
            .AddSingleton<IEpisodeDownloadService, EpisodeDownloadService>()
            .AddHostedService<PodcastScanExclusionBackfill>();
}