// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Album.Plugin.Engine;

internal static class ServiceCollectionExtensions
{
    public static void AddEngineServices(this IServiceCollection services)
    {
        services.AddSingleton<IEngineContributor, AlbumEngineContributor>();
    }
}