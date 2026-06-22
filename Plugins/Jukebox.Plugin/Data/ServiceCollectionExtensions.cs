// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Infrastructure.Data;
using Jukebox.Plugin.Data.Repository;
using Microsoft.Extensions.DependencyInjection;

namespace Jukebox.Plugin.Data;

internal static class ServiceCollectionExtensions
{
    public static void AddDataServices(this IServiceCollection services)
    {
        services
            .AddDbContext<JukeboxContext>()
            .AddScoped<IJukeboxRepository, JukeboxRepository>()
            .AddUnitOfWork<JukeboxContext>()
            .AddDatabaseMigrator<JukeboxContext>();
    }
}
