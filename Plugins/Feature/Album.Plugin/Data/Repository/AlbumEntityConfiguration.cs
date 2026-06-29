// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;
using Album.Plugin.Artwork;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Album.Plugin.Data.Repository;

internal class AlbumEntityConfiguration : IEntityTypeConfiguration<Models.Album>
{
    public void Configure(EntityTypeBuilder<Models.Album> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Version).IsConcurrencyToken();
        builder.ToTable("Alb_Album");

        builder.Ignore(x => x.OrderedTracks);
        builder.Ignore(x => x.Artist);
        builder.Ignore(x => x.MediaPool);

        builder.Property(x => x.MediaPoolId).IsRequired();
        builder.Property(x => x.DirectoryPath).IsRequired();

        builder.Property(x => x.MbReleaseGroupId).IsRequired(false);

        var genresConverter = new ValueConverter<List<string>, string>(
            v => JsonSerializer.Serialize(v, AlbumJsonContext.Default.ListString),
            v => JsonSerializer.Deserialize(v, AlbumJsonContext.Default.ListString) ?? new List<string>());

        var genresComparer = new ValueComparer<List<string>>(
            (a, b) => (a ?? new List<string>()).SequenceEqual(b ?? new List<string>()),
            c => c == null ? 0 : c.Aggregate(0, (hash, v) => HashCode.Combine(hash, v.GetHashCode())),
            c => c == null ? new List<string>() : c.ToList());

        builder.Property(x => x.Genres)
            .HasConversion(genresConverter, genresComparer)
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

        builder.HasIndex(x => new
        {
            x.Name,
            x.ArtistId
        });
        builder.HasIndex(x => new
        {
            x.MediaPoolId,
            x.DirectoryPath
        });
        builder.HasIndex(x => x.MbReleaseGroupId);
        builder.HasIndex(x => x.SortName);
    }
}