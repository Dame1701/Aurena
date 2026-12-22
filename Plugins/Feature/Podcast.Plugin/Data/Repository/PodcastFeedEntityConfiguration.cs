// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Podcast.Plugin.Data.Models;

namespace Podcast.Plugin.Data.Repository;

internal sealed class PodcastFeedEntityConfiguration : IEntityTypeConfiguration<PodcastFeed>
{
    public void Configure(EntityTypeBuilder<PodcastFeed> builder)
    {
        builder.ToTable("Pod_Feed");
        builder.HasKey(f => f.CollectionId);
        builder.Property(f => f.CollectionId).ValueGeneratedNever();
        builder.Property(f => f.FeedUrl).IsRequired();

        builder.Ignore(f => f.OrderedTracks);

        builder
            .HasMany(f => f.Episodes)
            .WithOne()
            .HasForeignKey(e => e.FeedId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}