// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Playlists.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aurena.Playlists.Repository;

internal class PlaylistEntityConfiguration : IEntityTypeConfiguration<Playlist>
{
    public void Configure(EntityTypeBuilder<Playlist> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Version).IsConcurrencyToken();
        builder.ToTable("Pls_Playlist");

        builder.Ignore(x => x.OrderedTracks);

        // Inherited from TrackCollection but meaningless for playlists; not persisted. ArtworkPath is kept
        // (mapped) for future playlist cover art.
        builder.Ignore(x => x.Artist);
        builder.Ignore(x => x.Year);

        builder.HasMany(x => x.PlaylistTracks)
            .WithOne()
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
    }
}