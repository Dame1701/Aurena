// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Playlists.Plugin.CompiledModels;
using Playlists.Plugin.Data.Models;

namespace Playlists.Plugin.Data.Repository;

public class PlaylistContext : DbContext
{
    public PlaylistContext()
    {
    }

    // Lets tests inject a SQLite in-memory connection; the app keeps using the default path below.
    public PlaylistContext(DbContextOptions<PlaylistContext> options) : base(options)
    {
    }

    // The smart-playlist facet read model: descriptive index, multi-valued genres, and play history.
    // internal — only this plugin's smart-playlist services query them. EF still includes them in the
    // model via the ApplyConfiguration calls below.
    internal DbSet<TrackIndexEntity> TrackIndex => Set<TrackIndexEntity>();

    internal DbSet<TrackGenreEntity> TrackGenres => Set<TrackGenreEntity>();

    internal DbSet<TrackPlayHistoryEntity> TrackPlayHistory => Set<TrackPlayHistoryEntity>();

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        if (options.IsConfigured)
        {
            return;
        }

        options.UseAurenaSqlite(PlaylistMigrationsHistory.TableName);
#if !EF_TOOLING
        options.UseModel(PlaylistContextModel.Instance);
#endif
#if DEBUG
        options.EnableSensitiveDataLogging();
#endif
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new PlaylistEntityConfiguration());
        modelBuilder.ApplyConfiguration(new PlaylistTrackEntityConfiguration());
        modelBuilder.ApplyConfiguration(new TrackIndexEntityConfiguration());
        modelBuilder.ApplyConfiguration(new TrackGenreEntityConfiguration());
        modelBuilder.ApplyConfiguration(new TrackPlayHistoryEntityConfiguration());
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder
            .Properties<PlaylistId>()
            .HaveConversion<PlaylistIdValueConverter>();
        configurationBuilder
            .Properties<PlaylistTrackId>()
            .HaveConversion<PlaylistTrackIdValueConverter>();
        configurationBuilder
            .Properties<TrackId>()
            .HaveConversion<TrackIdValueConverter>();
        configurationBuilder
            .Properties<ArtistId>()
            .HaveConversion<ArtistIdValueConverter>();
        configurationBuilder
            .Properties<SourceId>()
            .HaveConversion<SourceIdValueConverter>();
        configurationBuilder.ApplyUtcDateTimeConventions();
    }
}