// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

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
