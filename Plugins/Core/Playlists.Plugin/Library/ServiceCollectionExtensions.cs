// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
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
            .AddSingleton<IPlaylistTrackResolver, PlaylistTrackResolver>()
            // Makes imported-playlist rows playable/exportable/streamable: it resolves a linked row back to
            // its absolute path, the same seam albums and retro use.
            .AddSingleton<ITrackSource, ImportedTrackSource>();
}