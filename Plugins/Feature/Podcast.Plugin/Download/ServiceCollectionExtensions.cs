// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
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