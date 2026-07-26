// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace RetroFormats.Plugin.Engine;

internal static class ServiceCollectionExtensions
{
    public static void AddEngineServices(this IServiceCollection services)
    {
        services.AddSingleton<RetroMediaPlayerEngineContributor>();
        services.AddSingleton<IEngineContributor>(
            sp => sp.GetRequiredService<RetroMediaPlayerEngineContributor>());
        services.AddSingleton<IRetroRenderer, NostalgicPlayerRetroRenderer>();
    }
}