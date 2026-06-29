// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Playlists.Plugin.Data.Models;

namespace Playlists.Plugin.Data.Repository;

internal sealed class TrackGenreEntityConfiguration : IEntityTypeConfiguration<TrackGenreEntity>
{
    public void Configure(EntityTypeBuilder<TrackGenreEntity> builder)
    {
        builder.ToTable("Pls_TrackGenre");
        builder.HasKey(x => new
        {
            x.SourceId,
            x.TrackId,
            x.Genre
        });

        // Genre rules compile to EXISTS over this table; index the genre for the lookup.
        builder.HasIndex(x => x.Genre);
    }
}