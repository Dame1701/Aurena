// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Podcast.Plugin.CompiledModels;
using Podcast.Plugin.Data.Models;

namespace Podcast.Plugin.Data.Repository;

internal class PodcastContext : DbContext
{
    public PodcastContext()
    {
    }

    public PodcastContext(DbContextOptions<PodcastContext> options) : base(options)
    {
    }

    public DbSet<PodcastFeed> Feeds => Set<PodcastFeed>();

    public DbSet<PodcastEpisode> Episodes => Set<PodcastEpisode>();

    public DbSet<ListenState> ListenStates => Set<ListenState>();

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        if (options.IsConfigured)
        {
            return;
        }

        options.UseAurenaSqlite("__PodcastPluginMigrationsHistory");
#if !EF_TOOLING
        options.UseModel(PodcastContextModel.Instance);
#endif
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new PodcastFeedEntityConfiguration());
        modelBuilder.ApplyConfiguration(new PodcastEpisodeEntityConfiguration());
        modelBuilder.ApplyConfiguration(new ListenStateEntityConfiguration());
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