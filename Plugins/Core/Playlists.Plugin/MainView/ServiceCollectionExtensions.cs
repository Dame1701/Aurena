// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI;
using Microsoft.Extensions.DependencyInjection;

namespace Playlists.Plugin.MainView;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddPlaylistMainView(this IServiceCollection services)
    {
        return services
            .AddSingleton<PlaylistsViewModel>()
            .AddSingleton<MediaPluginViewModel>(sp => sp.GetRequiredService<PlaylistsViewModel>());
    }
}