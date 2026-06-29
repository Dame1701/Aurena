// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Playlists.Plugin.Data.Models;

namespace Playlists.Plugin.Data.Repository;

internal sealed class TrackIndexEntityConfiguration : IEntityTypeConfiguration<TrackIndexEntity>
{
    public void Configure(EntityTypeBuilder<TrackIndexEntity> builder)
    {
        builder.ToTable("Pls_TrackIndex");
        builder.HasKey(x => new
        {
            x.SourceId,
            x.TrackId
        });

        // Indexes on the filterable/sortable columns so the engine's WHERE/ORDER scales on large
        // libraries (the same approach the album grid takes with SortName).
        builder.HasIndex(x => x.Name);
        builder.HasIndex(x => x.AlbumName);
        builder.HasIndex(x => x.ArtistName);
        builder.HasIndex(x => x.DateAddedUtc);
        builder.HasIndex(x => x.TrackType);

        // No index on ArtistId yet. The column is populated for a future artist-rename re-sync, but until
        // that feature queries by it (UPDATE ... WHERE ArtistId = @id) an index would only add write cost on
        // every upsert. Add it alongside the feature that reads it.

        // No index on Rating either. Unlike the descriptive columns above it is fast-changing — every
        // rating set rewrites it via RatingFacetSync — so an index would add write cost on each change,
        // and the engine's rating sort runs over the query projection (a temp B-tree) rather than this
        // column. Add one only if a rating-ordered scan over this table proves hot.
    }
}