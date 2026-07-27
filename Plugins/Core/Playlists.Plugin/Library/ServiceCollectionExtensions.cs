// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.MediaLibrary;
using Microsoft.Extensions.DependencyInjection;

namespace Playlists.Plugin.Library;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddPlaylistSource(this IServiceCollection services)
        => services
            .AddSingleton<IPlaylistSource, PlaylistSource>()
            // Resolves a playlist's path-less rows back to real, path-bearing tracks for export — the
            // submit-time step that lets a playlist feed the shared collection-export pipeline.
            .AddSingleton<IPlaylistTrackResolver, PlaylistTrackResolver>();
}