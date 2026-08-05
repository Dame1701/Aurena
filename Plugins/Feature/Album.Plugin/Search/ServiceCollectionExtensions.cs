// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Remote;
using Aurena.Extensibility;
using Aurena.UI;
using Microsoft.Extensions.DependencyInjection;

namespace Album.Plugin.Search;

internal static class ServiceCollectionExtensions
{
    public static void AddSearchServices(this IServiceCollection services)
    {
        services
            .AddSingleton<ISearchService, SearchService>()
            .AddSingleton<AlbumRemoteSearchProvider>()
            .AddSingleton<IRemoteSearchProvider>(sp => sp.GetRequiredService<AlbumRemoteSearchProvider>())
            .AddSingleton<IGlobalSearchProvider, AlbumGlobalSearchProvider>()
            .AddSingleton<ISearchTileArtworkResolver, AlbumSearchTileArtworkResolver>();
    }
}