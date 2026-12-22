// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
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