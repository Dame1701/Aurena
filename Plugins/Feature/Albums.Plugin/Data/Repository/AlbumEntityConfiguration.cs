// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using Albums.Plugin.Artwork;
using Albums.Plugin.Data.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Albums.Plugin.Data.Repository;

internal class AlbumEntityConfiguration : IEntityTypeConfiguration<Album>
{
    public void Configure(EntityTypeBuilder<Album> builder)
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

        // The three comparer lambdas delegate to named static methods rather than inlining their bodies:
        // the compiled-model generator re-emits a ValueComparer's expressions as C# source, and on the
        // inlined form it drops the parentheses around a leading `(x ?? y).Method()` — producing
        // `a ?? [].SequenceEqual(b)` (List ?? bool), which won't compile. A method-call expression is
        // rendered verbatim as `GenresEqual(a, b)`, so the null-coalescing logic lives in ordinary compiled
        // code the generator never rewrites. See GenresEqual/GenresHash/GenresSnapshot below.
        var genresComparer = new ValueComparer<List<string>>(
            (a, b) => GenresEqual(a, b),
            c => GenresHash(c),
            c => GenresSnapshot(c));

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

    // Genres value-comparer logic, kept as named methods so the compiled-model generator emits plain calls
    // (GenresEqual(a, b)) instead of re-rendering the bodies — which mis-parenthesises the null-coalesce.
    // internal (not private) so the generated compiled model, in a sibling namespace of the same assembly,
    // can call them.
    internal static bool GenresEqual(List<string>? a, List<string>? b)
        => (a ?? new List<string>()).SequenceEqual(b ?? new List<string>());

    internal static int GenresHash(List<string>? c)
        => c == null ? 0 : c.Aggregate(0, (hash, v) => HashCode.Combine(hash, v.GetHashCode()));

    internal static List<string> GenresSnapshot(List<string>? c)
        => c == null ? new List<string>() : c.ToList();
}