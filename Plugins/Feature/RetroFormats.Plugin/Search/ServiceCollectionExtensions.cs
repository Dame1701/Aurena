// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Remote;
using Aurena.Extensibility;
using Microsoft.Extensions.DependencyInjection;
using RetroFormats.Plugin.Badges;

namespace RetroFormats.Plugin.Search;

internal static class ServiceCollectionExtensions
{
    public static void AddSearchServices(this IServiceCollection services)
    {
        services
            .AddSingleton<RetroSearchService>()
            .AddSingleton<IRemoteSearchProvider, RetroRemoteSearchProvider>()
            .AddSingleton<IGlobalSearchProvider, RetroGlobalSearchProvider>()
            // Declares the plugin's format + platform + "Retro" badges into the host's central IBadgeRegistry.
            .AddSingleton<IBadgeCatalogContributor, RetroBadgeContributor>();
    }
}