// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core;
using Audora.Core.TypedIds;
using Microsoft.EntityFrameworkCore;

namespace Audora.Playlists.Repository;

public class PlaylistContext : DbContext
{
    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        options.UseSqlite($"Data Source={AudoraPaths.DatabasePath}",
            b => b.MigrationsHistoryTable("__PlaylistPluginMigrationsHistory"));
        options.EnableSensitiveDataLogging();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new PlaylistEntityConfiguration());
        modelBuilder.ApplyConfiguration(new PlaylistTrackEntityConfiguration());
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder
            .Properties<PlaylistId>()
            .HaveConversion<PlaylistIdValueConverter>();
        configurationBuilder
            .Properties<PlaylistTrackId>()
            .HaveConversion<PlaylistTrackIdValueConverter>();
    }
}