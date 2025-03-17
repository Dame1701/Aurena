// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.TypedIds;
using Audora.Infrastructure.Converters;
using Audora.Infrastructure.EntityConfiguration;
using Microsoft.EntityFrameworkCore;

namespace Audora.Infrastructure;

public class MusicCollectionContext : DbContext
{
    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        options.UseSqlite("Data Source=music-collection.db");
        options.EnableSensitiveDataLogging();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new AlbumEntityConfiguration());
        modelBuilder.ApplyConfiguration(new PlaylistEntityConfiguration());
        modelBuilder.ApplyConfiguration(new TrackEntityConfiguration());
        modelBuilder.ApplyConfiguration(new PlaylistTrackEntityConfiguration());
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder
            .Properties<AlbumId>()
            .HaveConversion<AlbumIdValueConverter>();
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