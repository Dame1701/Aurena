// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Data.CompiledModels;
using Aurena.Data.EntityConfiguration;
using Aurena.Data.Reconciliation;
using Aurena.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Aurena.Data;

internal class AurenaContext : DbContext
{
    public AurenaContext()
    {
    }

    // Lets tests inject a SQLite in-memory connection; the app keeps using the default path below.
    public AurenaContext(DbContextOptions<AurenaContext> options) : base(options)
    {
    }

    public DbSet<MediaPool> MediaPools => Set<MediaPool>();

    public DbSet<TrackRating> TrackRatings => Set<TrackRating>();

    internal DbSet<PendingReconciliation> PendingReconciliations => Set<PendingReconciliation>();

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        if (options.IsConfigured)
        {
            return;
        }

        options.UseAurenaSqlite("__AurenaMigrationsHistory");
#if !EF_TOOLING
        options.UseModel(AurenaContextModel.Instance);
#endif
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new MediaPoolEntityConfiguration());
        modelBuilder.ApplyConfiguration(new TrackRatingEntityConfiguration());
        modelBuilder.ApplyConfiguration(new PendingReconciliationEntityConfiguration());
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
            .Properties<SourceId>()
            .HaveConversion<SourceIdValueConverter>();
        configurationBuilder.ApplyUtcDateTimeConventions();
    }
}