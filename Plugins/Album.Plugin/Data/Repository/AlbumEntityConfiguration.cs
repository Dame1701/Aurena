// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Album.Plugin.Data.Repository;

internal class AlbumEntityConfiguration : IEntityTypeConfiguration<Models.Album>
{
    public void Configure(EntityTypeBuilder<Models.Album> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.ToTable("Alb_Album");

        builder.Ignore(x => x.OrderedTracks);
        builder.Ignore(x => x.Artist);
        builder.Ignore(x => x.MediaPoolId);
        builder.Ignore(x => x.MediaPool);

        builder.Property(x => x.MbReleaseGroupId).IsRequired(false);

        builder.Property(x => x.Genres)
            .HasConversion(
                v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                v => JsonSerializer.Deserialize<List<string>>(v, (JsonSerializerOptions?)null) ?? new List<string>())
            .HasColumnType("TEXT")
            .IsRequired(false);

        builder.HasMany(x => x.Tracks)
            .WithOne()
            .HasForeignKey(t => t.AlbumId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(x => x.ArtistRef)
            .WithMany()
            .HasForeignKey(x => x.ArtistId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.Name, x.ArtistId });
        builder.HasIndex(x => x.MbReleaseGroupId);
    }
}