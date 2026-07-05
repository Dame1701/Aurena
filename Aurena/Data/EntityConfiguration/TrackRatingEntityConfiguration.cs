// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Models;
using Aurena.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aurena.Data.EntityConfiguration;

internal class TrackRatingEntityConfiguration : IEntityTypeConfiguration<TrackRating>
{
    public void Configure(EntityTypeBuilder<TrackRating> builder)
    {
        builder.Property(x => x.SourceId).HasConversion(new SourceIdValueConverter());
        builder.HasKey(x => new
        {
            x.SourceId,
            x.TrackId
        });
        builder.ToTable("Aud_TrackRating");
    }
}