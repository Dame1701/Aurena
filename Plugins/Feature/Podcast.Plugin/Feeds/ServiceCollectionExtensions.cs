// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.Extensions.DependencyInjection;

namespace Podcast.Plugin.Feeds;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddFeedServices(this IServiceCollection services)
        => services.AddSingleton<IPodcastFeedReader, RssPodcastFeedReader>();
}