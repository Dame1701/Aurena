// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Remote;
using Microsoft.Extensions.DependencyInjection;

namespace RetroFormats.Plugin.Search;

internal static class ServiceCollectionExtensions
{
    public static void AddSearchServices(this IServiceCollection services)
    {
        services
            .AddSingleton<RetroSearchService>()
            .AddSingleton<RetroSearchResultsViewModel>()
            .AddSingleton<IRemoteSearchProvider, RetroRemoteSearchProvider>();
    }
}