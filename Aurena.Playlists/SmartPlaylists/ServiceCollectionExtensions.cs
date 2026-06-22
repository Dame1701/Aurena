// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Playlists.SmartPlaylists;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSmartPlaylists(this IServiceCollection services)
    {
        return services
            .AddSingleton<BuiltInSmartPlaylists>()
            .AddTransient<SmartPlaylistEditorViewModel>()
            .AddSingleton<Func<SmartPlaylistEditorViewModel>>(sp =>
                sp.GetRequiredService<SmartPlaylistEditorViewModel>)
            .AddSingleton<ISmartPlaylistEditorLauncher, SmartPlaylistEditorLauncher>();
    }
}
