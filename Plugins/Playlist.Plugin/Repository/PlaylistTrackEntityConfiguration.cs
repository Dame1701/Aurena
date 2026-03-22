// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Playlist.Plugin.Models;

namespace Playlist.Plugin.Repository;

internal class PlaylistTrackEntityConfiguration : IEntityTypeConfiguration<PlaylistTrack>
{
    public void Configure(EntityTypeBuilder<PlaylistTrack> builder)
    {
        builder.HasKey(a => a.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.ToTable("Pls_PlaylistTrack");

        builder
            .HasOne(pt => pt.Track)
            .WithMany()
            .IsRequired();
    }
}