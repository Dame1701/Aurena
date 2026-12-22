// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Aurena.Core.TrackIndex;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data.CompiledModels;
using Aurena.Infrastructure.Data.EntityConfiguration;
using Aurena.Infrastructure.Data.Reconciliation;
using Microsoft.EntityFrameworkCore;

namespace Aurena.Infrastructure.Data;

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

    public DbSet<TrackFavourite> TrackFavourites => Set<TrackFavourite>();

    public DbSet<TrackLoudness> TrackLoudnesses => Set<TrackLoudness>();

    public DbSet<PlayQueueEntry> PlayQueueEntries => Set<PlayQueueEntry>();

    public DbSet<RemotePlayQueue> RemotePlayQueues => Set<RemotePlayQueue>();

    internal DbSet<PendingReconciliation> PendingReconciliations => Set<PendingReconciliation>();

    // The track-facet read model: descriptive index, multi-valued genres, and play history. Kernel-owned,
    // co-located with TrackRating so a rating filter/sort joins in one SQL statement. internal — read
    // through ITrackFacetReader, written through ITrackIndex / IPlayHistoryService; no plugin sees the set.
    internal DbSet<TrackFacetRow> TrackFacets => Set<TrackFacetRow>();

    internal DbSet<TrackGenreRow> TrackGenres => Set<TrackGenreRow>();

    internal DbSet<TrackPlayHistoryRow> TrackPlayHistory => Set<TrackPlayHistoryRow>();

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
        modelBuilder.ApplyConfiguration(new TrackFavouriteEntityConfiguration());
        modelBuilder.ApplyConfiguration(new TrackLoudnessEntityConfiguration());
        modelBuilder.ApplyConfiguration(new PlayQueueEntryEntityConfiguration());
        modelBuilder.ApplyConfiguration(new RemotePlayQueueEntityConfiguration());
        modelBuilder.ApplyConfiguration(new PendingReconciliationEntityConfiguration());
        modelBuilder.ApplyConfiguration(new TrackFacetRowEntityConfiguration());
        modelBuilder.ApplyConfiguration(new TrackGenreRowEntityConfiguration());
        modelBuilder.ApplyConfiguration(new TrackPlayHistoryRowEntityConfiguration());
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
        configurationBuilder
            .Properties<ArtistId>()
            .HaveConversion<ArtistIdValueConverter>();
        configurationBuilder.ApplyUtcDateTimeConventions();
    }
}