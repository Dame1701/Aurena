// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.TypedIds;
using Microsoft.EntityFrameworkCore;

namespace Album.Plugin.Repository;

public class AlbumContext : DbContext
{
    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        options.UseSqlite("Data Source=audora-datastore.db",
            b => b.MigrationsHistoryTable("__AlbumMigrationsHistory"));
        options.EnableSensitiveDataLogging();
    }

    public DbSet<Models.MediaPool> MediaPools => Set<Models.MediaPool>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new AlbumEntityConfiguration());
        modelBuilder.ApplyConfiguration(new TrackEntityConfiguration());
        modelBuilder.ApplyConfiguration(new MediaPoolEntityConfiguration());
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder
            .Properties<AlbumId>()
            .HaveConversion<AlbumIdValueConverter>();
        configurationBuilder
            .Properties<TrackId>()
            .HaveConversion<TrackIdValueConverter>();
    }
}