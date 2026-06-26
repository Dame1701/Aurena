// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;
using Playlists.Plugin.Data.Repository;

namespace Playlists.Plugin.Data;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddPlaylistData(this IServiceCollection services)
        => services
            .AddDbContext<PlaylistContext>()
            .AddUnitOfWork<PlaylistContext>()
            .AddDatabaseMigrator<PlaylistContext>(PlaylistMigrationsHistory.RenameLegacyTableAsync)
            .AddScoped<PlaylistRepository>();
}