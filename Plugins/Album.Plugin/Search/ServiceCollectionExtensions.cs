// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Remote;
using Audora.UI;
using Microsoft.Extensions.DependencyInjection;

namespace Album.Plugin.Search;

public static class ServiceCollectionExtensions
{
    public static void AddSearchServices(this IServiceCollection services)
    {
        services
            .AddSingleton<ISearchService, SearchService>()
            .AddSingleton<SearchResultsViewModel>()
            .AddSingleton<ISearchResultsViewModel>(sp => sp.GetRequiredService<SearchResultsViewModel>())
            .AddSingleton<AlbumRemoteSearchProvider>()
            .AddSingleton<IRemoteSearchProvider>(sp => sp.GetRequiredService<AlbumRemoteSearchProvider>());
    }
}
