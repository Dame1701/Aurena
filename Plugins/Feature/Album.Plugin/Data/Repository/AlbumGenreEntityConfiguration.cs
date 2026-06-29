// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Data.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Album.Plugin.Data.Repository;

internal class AlbumGenreEntityConfiguration : IEntityTypeConfiguration<AlbumGenre>
{
    public void Configure(EntityTypeBuilder<AlbumGenre> builder)
    {
        builder.ToTable("Alb_AlbumGenre");

        // An album lists each genre once; the composite key enforces that and indexes the lookup by album.
        builder.HasKey(x => new
        {
            x.AlbumId,
            x.Name
        });

        // Genre browsing (getGenres / getSongsByGenre / byGenre) filters and groups on Name.
        builder.HasIndex(x => x.Name);

        // FK to the album without a navigation on either side — this table is a derived index the
        // repository maintains explicitly, not part of the album's domain graph. Cascade so the index
        // rows die with the album.
        builder.HasOne<Models.Album>()
            .WithMany()
            .HasForeignKey(x => x.AlbumId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
    }
}