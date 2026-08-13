// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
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
