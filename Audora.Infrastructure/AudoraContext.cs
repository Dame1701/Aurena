// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using Audora.Core.TypedIds;
using Audora.Infrastructure.CompiledModels;
using Audora.Infrastructure.Data;
using Audora.Infrastructure.EntityConfiguration;
using Microsoft.EntityFrameworkCore;

namespace Audora.Infrastructure;

public class AudoraContext : DbContext
{
    public AudoraContext()
    {
    }

    // Lets tests inject a SQLite in-memory connection; the app keeps using the default path below.
    public AudoraContext(DbContextOptions<AudoraContext> options) : base(options)
    {
    }

    public DbSet<MediaPool> MediaPools => Set<MediaPool>();

    public DbSet<TrackRating> TrackRatings => Set<TrackRating>();

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        if (options.IsConfigured)
        {
            return;
        }

        options.UseAudoraSqlite("__AudoraMigrationsHistory", migrationsAssembly: "Audora");
        options.UseModel(AudoraContextModel.Instance);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new MediaPoolEntityConfiguration());
        modelBuilder.ApplyConfiguration(new TrackRatingEntityConfiguration());
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder
            .Properties<TrackId>()
            .HaveConversion<TrackIdValueConverter>();
        configurationBuilder
            .Properties<MediaPoolId>()
            .HaveConversion<MediaPoolIdValueConverter>();
        configurationBuilder.ApplyUtcDateTimeConventions();
    }
}