// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RetroFormats.Plugin.Data.Models;

namespace RetroFormats.Plugin.Data.Repository;

internal class RetroCollectionConfiguration : IEntityTypeConfiguration<RetroCollection>
{
    public void Configure(EntityTypeBuilder<RetroCollection> builder)
    {
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.ToTable("Ret_RetroCollection");
        builder.Property(c => c.MediaPoolId).IsRequired(false);
        builder.HasMany(c => c.Tracks)
            .WithOne()
            .HasForeignKey(t => t.CollectionId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.SetNull);
    }
}