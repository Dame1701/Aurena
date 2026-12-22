// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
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
#if !EF_TOOLING
        // Bind the checked-in compiled model at runtime for fast startup; the EF design-time tools skip it
        // (EF_TOOLING) so `migrations add` / `dbcontext optimize` rebuild the model from OnModelCreating and
        // see model changes like a new column.
        options.UseModel(RetroContextModel.Instance);
#endif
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