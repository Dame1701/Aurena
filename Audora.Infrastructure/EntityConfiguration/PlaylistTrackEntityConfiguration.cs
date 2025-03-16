// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Audora.Infrastructure.EntityConfiguration;

internal class PlaylistTrackEntityConfiguration : IEntityTypeConfiguration<PlaylistTrack>
{
    public void Configure(EntityTypeBuilder<PlaylistTrack> builder)
    {
        builder.HasKey(a => a.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder
            .HasOne(pt => pt.Track)
            .WithMany()
            .IsRequired();
    }
}