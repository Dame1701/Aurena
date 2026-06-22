// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace RetroFormats.Plugin.Scan;

internal static class ServiceCollectionExtensions
{
    public static void AddScanServices(this IServiceCollection services)
    {
        services.AddSingleton<RetroScanService>();
    }
}
