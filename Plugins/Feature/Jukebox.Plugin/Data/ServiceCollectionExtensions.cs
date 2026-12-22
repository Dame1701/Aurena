// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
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