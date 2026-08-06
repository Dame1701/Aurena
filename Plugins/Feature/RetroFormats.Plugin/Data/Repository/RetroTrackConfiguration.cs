// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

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
        builder.Ignore(t => t.DiscNumber);
        builder.Ignore(t => t.SourceId);
        builder.Ignore(t => t.Rating);
        builder.Ignore(t => t.Loudness);
    }
}