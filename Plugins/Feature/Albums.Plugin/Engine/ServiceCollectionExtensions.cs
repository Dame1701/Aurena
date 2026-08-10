// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Albums.Plugin.Engine;

internal static class ServiceCollectionExtensions
{
    public static void AddEngineServices(this IServiceCollection services)
    {
        services.AddSingleton<IEngineContributor, AlbumEngineContributor>();
    }
}