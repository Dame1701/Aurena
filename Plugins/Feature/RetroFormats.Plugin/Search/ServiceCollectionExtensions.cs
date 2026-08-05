// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Remote;
using Aurena.Extensibility;
using Microsoft.Extensions.DependencyInjection;

namespace RetroFormats.Plugin.Search;

internal static class ServiceCollectionExtensions
{
    public static void AddSearchServices(this IServiceCollection services)
    {
        services
            .AddSingleton<RetroSearchService>()
            .AddSingleton<IRemoteSearchProvider, RetroRemoteSearchProvider>()
            .AddSingleton<IGlobalSearchProvider, RetroGlobalSearchProvider>();
    }
}