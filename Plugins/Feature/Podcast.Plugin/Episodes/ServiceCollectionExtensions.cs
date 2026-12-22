// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Podcast.Plugin.Episodes;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddEpisodeServices(this IServiceCollection services)
        => services
            .AddSingleton<ITrackSource, PodcastTrackSource>()
            .AddSingleton<PodcastDetailsViewModel>();
}