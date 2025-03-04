// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using MusicPlayer.Core.TypedIds;
using MusicPlayer.Infrastructure.Converters;
using MusicPlayer.Infrastructure.EntityConfiguration;

namespace MusicPlayer.Infrastructure;

public class MusicCollectionContext : DbContext
{
    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        options.UseSqlite("Data Source=music-collection.db");
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new AlbumEntityConfiguration());
        modelBuilder.ApplyConfiguration(new TrackEntityConfiguration());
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