// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Playlists.Plugin.Data.Models;

namespace Playlists.Plugin.Data.Repository;

internal sealed class TrackPlayHistoryEntityConfiguration : IEntityTypeConfiguration<TrackPlayHistoryEntity>
{
    public void Configure(EntityTypeBuilder<TrackPlayHistoryEntity> builder)
    {
        builder.ToTable("Pls_TrackPlayHistory");
        builder.HasKey(x => new
        {
            x.SourceId,
            x.TrackId
        });

        // No secondary index on PlayCount / LastPlayedUtc. The smart-playlist engine joins this table from
        // Pls_TrackIndex on (SourceId, TrackId) — served by the primary key — and its play-count / last-played
        // sorts and filters run over that join's projection, which a column index here cannot satisfy (verified
        // via EXPLAIN QUERY PLAN: the sorts use a temp B-tree, never these indexes). Add one only with a query
        // that scans this table directly in PlayCount / LastPlayedUtc order.
    }
}