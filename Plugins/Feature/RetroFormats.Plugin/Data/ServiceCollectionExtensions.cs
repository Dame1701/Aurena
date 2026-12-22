// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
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