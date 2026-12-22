// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Playlists.Plugin.CompiledModels;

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

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        if (options.IsConfigured)
        {
            return;
        }

        options.UseAurenaSqlite("__PlaylistMigrationsHistory");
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
            .Properties<SourceId>()
            .HaveConversion<SourceIdValueConverter>();
        configurationBuilder.ApplyUtcDateTimeConventions();
    }
}