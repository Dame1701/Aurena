// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Remote;
using Aurena.Extensibility;
using Aurena.UI;
using Microsoft.Extensions.DependencyInjection;

namespace Albums.Plugin.Search;

internal static class ServiceCollectionExtensions
{
    public static void AddSearchServices(this IServiceCollection services)
    {
        services
            .AddSingleton<SearchService>()
            .AddSingleton<IAlbumSearchIndex>(sp => sp.GetRequiredService<SearchService>())
            .AddSingleton<IAlbumSearch>(sp => sp.GetRequiredService<SearchService>())
            .AddSingleton<AlbumRemoteSearchProvider>()
            .AddSingleton<IRemoteSearchProvider>(sp => sp.GetRequiredService<AlbumRemoteSearchProvider>())
            .AddSingleton<IGlobalSearchProvider, AlbumGlobalSearchProvider>()
            .AddSingleton<ISearchTileArtworkResolver, AlbumSearchTileArtworkResolver>();
    }
}