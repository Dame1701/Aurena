// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Infrastructure.Data;
using Aurena.Playlists.Data.Repository;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Playlists.Data;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddPlaylistData(this IServiceCollection services)
    {
        return services
            .AddDbContext<PlaylistContext>()
            .AddUnitOfWork<PlaylistContext>()
            .AddDatabaseMigrator<PlaylistContext>(PlaylistMigrationsHistory.RenameLegacyTableAsync)
            .AddScoped<PlaylistRepository>();
    }
}
