// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.Extensions.DependencyInjection;

namespace Podcast.Plugin.Artwork;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddArtworkServices(this IServiceCollection services)
        => services.AddSingleton<IPodcastArtworkCache, PodcastArtworkCache>();
}