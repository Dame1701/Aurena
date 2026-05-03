// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core;
using Audora.Core.Models;
using Audora.Core.TypedIds;
using Microsoft.EntityFrameworkCore;

namespace Playlist.Plugin.Repository;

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
        modelBuilder.Entity<Track>()
            .ToTable("Alb_AlbumTrack", t => t.ExcludeFromMigrations())
            .Ignore(t => t.Sidecar);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder
            .Properties<PlaylistId>()
            .HaveConversion<PlaylistIdValueConverter>();
        configurationBuilder
            .Properties<TrackId>()
            .HaveConversion<TrackIdValueConverter>();
        configurationBuilder
            .Properties<PlaylistTrackId>()
            .HaveConversion<PlaylistTrackIdValueConverter>();
    }
}