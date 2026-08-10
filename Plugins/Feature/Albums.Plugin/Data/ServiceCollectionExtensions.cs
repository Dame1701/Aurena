// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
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
            .AddScoped<IAlbumRepository, AlbumRepository>()
            .AddUnitOfWork<AlbumContext>()
            .AddDatabaseMigrator<AlbumContext>();
    }
}