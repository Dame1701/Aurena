// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.Extensions.DependencyInjection;

namespace Podcast.Plugin.Shared;

internal static class PodcastHttpClient
{
    public const string Name = "podcast";

    private const string UserAgent = "Aurena/1.0 (+https://github.com/aurena)";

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