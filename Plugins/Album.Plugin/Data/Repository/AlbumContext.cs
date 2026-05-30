// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Data.Models;
using Audora.Core;
using Audora.Core.Models;
using Audora.Core.TypedIds;
using Microsoft.EntityFrameworkCore;

namespace Album.Plugin.Data.Repository;

public class AlbumContext : DbContext
{
    public AlbumContext()
    {
    }

    // Lets tests inject a SQLite in-memory connection; the app keeps using the default path below.
    public AlbumContext(DbContextOptions<AlbumContext> options) : base(options)
    {
    }

    public DbSet<TrackFingerprint> TrackFingerprints => Set<TrackFingerprint>();

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        if (options.IsConfigured)
        {
            return;
        }

        options.UseSqlite($"Data Source={AudoraPaths.DatabasePath}",
            b => b.MigrationsHistoryTable("__AlbumPluginMigrationsHistory"));
        options.EnableSensitiveDataLogging();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new ArtistEntityConfiguration());
        modelBuilder.ApplyConfiguration(new AlbumEntityConfiguration());
        modelBuilder.ApplyConfiguration(new TrackEntityConfiguration());
        modelBuilder.ApplyConfiguration(new TrackFingerprintEntityConfiguration());

        // MediaPool is owned by AudoraContext — map to the shared table without managing it.
        modelBuilder.Entity<MediaPool>().ToTable("Aud_MediaPool", t => t.ExcludeFromMigrations());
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
    }
}