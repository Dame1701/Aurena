// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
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
            .AddDatabaseMigrator<PlaylistContext>()
            .AddScoped<PlaylistRepository>();
}