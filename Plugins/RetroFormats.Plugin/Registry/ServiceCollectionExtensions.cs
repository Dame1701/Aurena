// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace RetroFormats.Plugin.Registry;

internal static class ServiceCollectionExtensions
{
    public static void AddRegistryServices(this IServiceCollection services)
    {
        services.AddSingleton<RetroAgentRegistry>();
    }
}
