// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Playlist.Plugin.Repository;

internal class PlaylistEntityConfiguration : IEntityTypeConfiguration<Audora.Core.Models.Playlist>
{
    public void Configure(EntityTypeBuilder<Audora.Core.Models.Playlist> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Ignore(x => x.OrderedTracks);

        builder.HasMany(x => x.PlaylistTracks)
            .WithOne()
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Cascade);
    }
}