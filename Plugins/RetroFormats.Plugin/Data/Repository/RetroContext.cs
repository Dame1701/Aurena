// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using RetroFormats.Plugin.CompiledModels;
using RetroFormats.Plugin.Data.Models;

namespace RetroFormats.Plugin.Data.Repository;

internal class RetroContext : DbContext
{
    public RetroContext()
    {
    }

    // Lets tests inject a SQLite in-memory connection; the app keeps using the default path below.
    public RetroContext(DbContextOptions<RetroContext> options) : base(options)
    {
    }

    public DbSet<RetroTrack> Tracks => Set<RetroTrack>();
    public DbSet<RetroCollection> Collections => Set<RetroCollection>();

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        if (options.IsConfigured)
        {
            return;
        }

        options.UseAurenaSqlite("__RetroPluginMigrationsHistory");
        options.UseModel(RetroContextModel.Instance);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new RetroCollectionConfiguration());
        modelBuilder.ApplyConfiguration(new RetroTrackConfiguration());
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder
            .Properties<TrackId>()
            .HaveConversion<TrackIdValueConverter>();
        configurationBuilder
            .Properties<MediaPoolId>()
            .HaveConversion<MediaPoolIdValueConverter>();
        configurationBuilder
            .Properties<RetroCollectionId>()
            .HaveConversion<RetroCollectionIdValueConverter>();
        configurationBuilder.ApplyUtcDateTimeConventions();
    }
}