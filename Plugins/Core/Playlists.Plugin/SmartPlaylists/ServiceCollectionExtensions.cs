// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.Extensions.DependencyInjection;

namespace Playlists.Plugin.SmartPlaylists;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSmartPlaylists(this IServiceCollection services)
    {
        return services
            // The smart-playlist query engine. The facet read model, its write seam (ITrackIndex), the
            // play recorder and the rating store all live in the kernel now; this engine reads them
            // through ITrackFacetReader (registered by the kernel via AddAurenaData).
            .AddSingleton<ITrackPropertyCatalog, TrackPropertyCatalog>()
            .AddSingleton<SmartPlaylistValidator>()
            .AddSingleton<QueryTranslator>()
            .AddSingleton<ISmartPlaylistEngine, SmartPlaylistEngine>()
            // The editor UI.
            .AddSingleton<BuiltInSmartPlaylists>()
            .AddTransient<SmartPlaylistEditorViewModel>()
            .AddSingleton<Func<SmartPlaylistEditorViewModel>>(sp =>
                sp.GetRequiredService<SmartPlaylistEditorViewModel>)
            .AddSingleton<ISmartPlaylistEditorLauncher, SmartPlaylistEditorLauncher>();
    }
}