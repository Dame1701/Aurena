// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.CompiledModels;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Album.Plugin.Data.Repository;

internal class AlbumContext : DbContext
{
    public AlbumContext()
    {
    }

    // Lets tests inject a SQLite in-memory connection; the app keeps using the default path below.
    public AlbumContext(DbContextOptions<AlbumContext> options) : base(options)
    {
    }

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        if (options.IsConfigured)
        {
            return;
        }

        options.UseAurenaSqlite("__AlbumPluginMigrationsHistory");
#if !EF_TOOLING
        options.UseModel(AlbumContextModel.Instance);
#endif
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new ArtistEntityConfiguration());
        modelBuilder.ApplyConfiguration(new AlbumEntityConfiguration());
        modelBuilder.ApplyConfiguration(new TrackEntityConfiguration());
        modelBuilder.ApplyConfiguration(new AlbumGenreEntityConfiguration());
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder
            .Properties<AlbumId>()
            .HaveConversion<AlbumIdValueConverter>();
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