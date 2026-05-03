// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Album.Plugin.Repository;

internal class TrackEntityConfiguration : IEntityTypeConfiguration<Track>
{
    public void Configure(EntityTypeBuilder<Track> builder)
    {
        builder.HasKey(a => a.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.ToTable("Alb_AlbumTrack");
        builder.Property(x => x.MediaPoolId).IsRequired(false);
        builder.Ignore(x => x.Sidecar);
    }
}