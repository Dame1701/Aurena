// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core;
using Audora.Core.Models;
using Audora.Core.TypedIds;
using Microsoft.EntityFrameworkCore;
using RetroFormats.Plugin.Data.Models;

namespace RetroFormats.Plugin.Data.Repository;

public class RetroContext : DbContext
{
    public DbSet<RetroTrack> Tracks => Set<RetroTrack>();
    public DbSet<RetroCollection> Collections => Set<RetroCollection>();

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        options.UseSqlite($"Data Source={AudoraPaths.DatabasePath}",
            b => b.MigrationsHistoryTable("__RetroPluginMigrationsHistory"));
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new RetroCollectionConfiguration());
        modelBuilder.ApplyConfiguration(new RetroTrackConfiguration());
        modelBuilder.Entity<MediaPool>().ToTable("Aud_MediaPool", t => t.ExcludeFromMigrations());
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder
            .Properties<TrackId>()
            .HaveConversion<TrackIdValueConverter>();
    }
}