// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aurena.Infrastructure.SmartPlaylists;

internal sealed class TrackIndexEntityConfiguration : IEntityTypeConfiguration<TrackIndexEntity>
{
    public void Configure(EntityTypeBuilder<TrackIndexEntity> builder)
    {
        builder.ToTable("Aur_TrackIndex");
        builder.HasKey(x => new { x.SourceId, x.TrackId });

        // Indexes on the filterable/sortable columns so the engine's WHERE/ORDER scales on large
        // libraries (the same approach the album grid takes with SortName).
        builder.HasIndex(x => x.Name);
        builder.HasIndex(x => x.AlbumName);
        builder.HasIndex(x => x.ArtistName);
        builder.HasIndex(x => x.DateAddedUtc);
        builder.HasIndex(x => x.TrackType);

        // Targets the future artist-rename re-sync: UPDATE ... WHERE ArtistId = @id.
        builder.HasIndex(x => x.ArtistId);
    }
}
