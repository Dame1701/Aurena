// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Scrobbling.Plugin.Data.Models;

namespace Scrobbling.Plugin.Data.Repository;

internal sealed class PendingListenEntityConfiguration : IEntityTypeConfiguration<PendingListen>
{
    public void Configure(EntityTypeBuilder<PendingListen> builder)
    {
        builder.ToTable("Scb_PendingListen");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedOnAdd();
        builder.Property(p => p.Target).IsRequired();
        builder.Property(p => p.TrackName).IsRequired();
        builder.Property(p => p.ArtistName).IsRequired();

        // The flush loop selects due rows for a target, oldest-first; index the columns it filters/orders on.
        builder.HasIndex(p => new
        {
            p.Target,
            p.NextAttemptUtc
        });
    }
}