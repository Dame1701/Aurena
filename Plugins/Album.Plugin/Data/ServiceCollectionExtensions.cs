// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Data.Repository;
using Aurena.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;

namespace Album.Plugin.Data;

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