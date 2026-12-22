// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TrackIndex;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aurena.Infrastructure.Data.EntityConfiguration;

internal sealed class TrackPlayHistoryRowEntityConfiguration : IEntityTypeConfiguration<TrackPlayHistoryRow>
{
    public void Configure(EntityTypeBuilder<TrackPlayHistoryRow> builder)
    {
        builder.ToTable("Idx_TrackPlayHistory");
        builder.HasKey(x => new
        {
            x.SourceId,
            x.TrackId
        });

        // No secondary index on PlayCount / LastPlayedUtc. The smart-playlist engine joins this table from
        // Idx_TrackFacet on (SourceId, TrackId) — served by the primary key — and its play-count / last-played
        // sorts and filters run over that join's projection, which a column index here cannot satisfy (verified
        // via EXPLAIN QUERY PLAN: the sorts use a temp B-tree, never these indexes). Add one only with a query
        // that scans this table directly in PlayCount / LastPlayedUtc order.
    }
}