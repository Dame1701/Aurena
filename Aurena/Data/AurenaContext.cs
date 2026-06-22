// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Data.CompiledModels;
using Aurena.Infrastructure.Data;
using Aurena.Data.EntityConfiguration;
using Aurena.Data.Reconciliation;
using Aurena.Data.SmartPlaylists;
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

    // Internal: the entities are Infrastructure-private. EF still includes them in the model via the
    // explicit ApplyConfiguration calls below; only this assembly's services query them.
    internal DbSet<TrackIndexEntity> TrackIndex => Set<TrackIndexEntity>();

    internal DbSet<TrackGenreEntity> TrackGenres => Set<TrackGenreEntity>();

    internal DbSet<TrackPlayHistoryEntity> TrackPlayHistory => Set<TrackPlayHistoryEntity>();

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
        modelBuilder.ApplyConfiguration(new TrackIndexEntityConfiguration());
        modelBuilder.ApplyConfiguration(new TrackGenreEntityConfiguration());
        modelBuilder.ApplyConfiguration(new TrackPlayHistoryEntityConfiguration());
        modelBuilder.ApplyConfiguration(new PendingReconciliationEntityConfiguration());
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder
            .Properties<TrackId>()
            .HaveConversion<TrackIdValueConverter>();
        configurationBuilder
            .Properties<ArtistId>()
            .HaveConversion<ArtistIdValueConverter>();
        configurationBuilder
            .Properties<MediaPoolId>()
            .HaveConversion<MediaPoolIdValueConverter>();
        configurationBuilder.ApplyUtcDateTimeConventions();
    }
}