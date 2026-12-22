// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.Extensions.DependencyInjection;

namespace Playlists.Plugin.Services;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddPlaylistLibrary(this IServiceCollection services)
    {
        return services
            .AddSingleton<PlaylistMediaLibrary>()
            .AddHostedService<PlaylistMediaLibrary>(sp => sp.GetRequiredService<PlaylistMediaLibrary>())
            .AddSingleton<ISmartPlaylistRefresher>(sp => sp.GetRequiredService<PlaylistMediaLibrary>());
    }
}