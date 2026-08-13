// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aurena.Infrastructure.Data.EntityConfiguration;

internal class TrackFavouriteEntityConfiguration : IEntityTypeConfiguration<TrackFavourite>
{
    public void Configure(EntityTypeBuilder<TrackFavourite> builder)
    {
        // The SourceId <-> Guid conversion is registered globally in AurenaContext.ConfigureConventions.
        builder.HasKey(x => new
        {
            x.SourceId,
            x.TrackId
        });
        builder.ToTable("Aud_TrackFavourite");
    }
}
