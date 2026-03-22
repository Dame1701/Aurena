// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Playlist.Plugin.Repository;

internal class PlaylistEntityConfiguration : IEntityTypeConfiguration<Models.Playlist>
{
    public void Configure(EntityTypeBuilder<Models.Playlist> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.ToTable("Pls_Playlist");

        builder.Ignore(x => x.OrderedTracks);

        builder.HasMany(x => x.PlaylistTracks)
            .WithOne()
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
    }
}