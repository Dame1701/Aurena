// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Podcast.Plugin.Data.Models;

namespace Podcast.Plugin.Data.Repository;

internal sealed class PodcastEpisodeEntityConfiguration : IEntityTypeConfiguration<PodcastEpisode>
{
    public void Configure(EntityTypeBuilder<PodcastEpisode> builder)
    {
        builder.ToTable("Pod_Episode");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.EpisodeGuid).IsRequired();
        builder.Property(e => e.EnclosureUrl).IsRequired();

        builder.HasIndex(e => e.FeedId);
        builder.HasIndex(e => e.EpisodeGuid);

        builder.Ignore(e => e.SourceId);
        builder.Ignore(e => e.DiscNumber);
        builder.Ignore(e => e.FilePath);
        builder.Ignore(e => e.SubsongIndex);
    }
}