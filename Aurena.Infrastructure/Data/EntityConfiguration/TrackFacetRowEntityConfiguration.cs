// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TrackIndex;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aurena.Infrastructure.Data.EntityConfiguration;

internal sealed class TrackFacetRowEntityConfiguration : IEntityTypeConfiguration<TrackFacetRow>
{
    public void Configure(EntityTypeBuilder<TrackFacetRow> builder)
    {
        builder.ToTable("Idx_TrackFacet");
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

        // Rating is not a column here — it lives in TrackRating in this same context and joins at query
        // time — so there is nothing to index for it (the old denormalised Rating column and its index are
        // gone with the co-location).
    }
}