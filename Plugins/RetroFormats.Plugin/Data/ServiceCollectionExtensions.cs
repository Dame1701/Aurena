// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;
using RetroFormats.Plugin.Data.Repository;

namespace RetroFormats.Plugin.Data;

internal static class ServiceCollectionExtensions
{
    public static void AddDataServices(this IServiceCollection services)
    {
        services
            .AddDbContext<RetroContext>()
            .AddScoped<RetroRepository>()
            .AddUnitOfWork<RetroContext>()
            .AddDatabaseMigrator<RetroContext>();
    }
}
