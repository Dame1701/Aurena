// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aurena.Infrastructure.Data.EntityConfiguration;

internal class TrackRatingEntityConfiguration : IEntityTypeConfiguration<TrackRating>
{
    public void Configure(EntityTypeBuilder<TrackRating> builder)
    {
        // The SourceId <-> Guid conversion is registered globally in AurenaContext.ConfigureConventions.
        builder.HasKey(x => new
        {
            x.SourceId,
            x.TrackId
        });
        builder.ToTable("Aud_TrackRating");
    }
}