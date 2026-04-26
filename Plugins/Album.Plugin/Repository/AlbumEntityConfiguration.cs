// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Album.Plugin.Repository;

internal class AlbumEntityConfiguration : IEntityTypeConfiguration<Models.Album>
{
    public void Configure(EntityTypeBuilder<Models.Album> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.ToTable("Alb_Album");

        builder.Ignore(x => x.OrderedTracks);
        builder.Ignore(x => x.Artist);

        builder.HasMany(x => x.Tracks).WithOne().IsRequired();
        builder.HasOne(x => x.MediaPool).WithMany().HasForeignKey(x => x.MediaPoolId).IsRequired(false);
        builder.HasOne(x => x.ArtistRef).WithMany().HasForeignKey(x => x.ArtistId).IsRequired();

        builder.Property(x => x.DirectoryPath).HasMaxLength(1000);
        builder.HasIndex(x => new { x.DirectoryPath, x.MediaPoolId }).IsUnique();
    }
}
