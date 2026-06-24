// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Podcast.Plugin.Data.Models;

namespace Podcast.Plugin.Data.Repository;

internal sealed class ListenStateEntityConfiguration : IEntityTypeConfiguration<ListenState>
{
    public void Configure(EntityTypeBuilder<ListenState> builder)
    {
        builder.ToTable("Pod_ListenState");
        builder.HasKey(s => s.EpisodeGuid);
        builder.Property(s => s.EpisodeGuid).ValueGeneratedNever();
    }
}