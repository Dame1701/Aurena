// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;
using Scrobbling.Plugin.Data.Repository;
using Scrobbling.Plugin.Scrobbling;

namespace Scrobbling.Plugin.Data;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddScrobbleDataServices(this IServiceCollection services)
        => services
            .AddDbContext<ScrobbleContext>()
            .AddSingleton<IScrobbleQueue, DurableScrobbleQueue>()
            .AddDatabaseMigrator<ScrobbleContext>();
}