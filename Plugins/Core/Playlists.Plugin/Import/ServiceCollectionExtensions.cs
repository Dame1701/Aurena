// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.Extensions.DependencyInjection;

namespace Playlists.Plugin.Import;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddPlaylistImport(this IServiceCollection services)
        => services.AddSingleton<IPlaylistImportService, PlaylistImportService>();
}