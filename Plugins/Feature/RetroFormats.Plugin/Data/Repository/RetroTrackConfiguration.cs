// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RetroFormats.Plugin.Data.Models;

namespace RetroFormats.Plugin.Data.Repository;

internal class RetroTrackConfiguration : IEntityTypeConfiguration<RetroTrack>
{
    public void Configure(EntityTypeBuilder<RetroTrack> builder)
    {
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.ToTable("Ret_RetroTrack");
        builder.Property(t => t.MediaPoolId).IsRequired(false);
        builder.Property(t => t.CollectionId).IsRequired(false);

        // The re-scan find-or-add looks a subsong up by exactly these three, once per subsong; without a
        // covering index each is a full table scan (O(n²) over a large library). Also fronts the pool-scoped
        // reads (loudness enumeration, orphan prune) since it leads with MediaPoolId.
        builder.HasIndex(t => new
        {
            t.MediaPoolId,
            t.FilePath,
            t.SubsongIndex
        });
        builder.Ignore(t => t.DiscNumber);
        builder.Ignore(t => t.SourceId);
        builder.Ignore(t => t.Rating);
        builder.Ignore(t => t.Loudness);
    }
}