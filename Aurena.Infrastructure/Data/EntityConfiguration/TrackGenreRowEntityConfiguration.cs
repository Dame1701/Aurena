// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TrackIndex;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aurena.Infrastructure.Data.EntityConfiguration;

internal sealed class TrackGenreRowEntityConfiguration : IEntityTypeConfiguration<TrackGenreRow>
{
    public void Configure(EntityTypeBuilder<TrackGenreRow> builder)
    {
        builder.ToTable("Idx_TrackGenre");
        builder.HasKey(x => new
        {
            x.SourceId,
            x.TrackId,
            x.Genre
        });

        // Genre rules compile to EXISTS over this table; index the genre for the lookup.
        builder.HasIndex(x => x.Genre);
    }
}