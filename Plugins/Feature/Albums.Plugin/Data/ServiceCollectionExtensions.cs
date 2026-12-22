// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Repository;
using Aurena.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;

namespace Albums.Plugin.Data;

internal static class ServiceCollectionExtensions
{
    public static void AddDataServices(this IServiceCollection services)
    {
        services
            .AddDbContext<AlbumContext>()
            .AddAlbumRepository()
            .AddUnitOfWork<AlbumContext>()
            .AddDatabaseMigrator<AlbumContext>();
    }

    // One scoped repository behind both ports, so the reads and the staged writes of a scope share a context.
    public static IServiceCollection AddAlbumRepository(this IServiceCollection services)
    {
        return services
            .AddScoped<AlbumRepository>()
            .AddScoped<IAlbumReader>(sp => sp.GetRequiredService<AlbumRepository>())
            .AddScoped<IAlbumWriter>(sp => sp.GetRequiredService<AlbumRepository>());
    }
}
