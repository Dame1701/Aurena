// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aurena.Infrastructure.SmartPlaylists;

internal sealed class TrackPlayHistoryEntityConfiguration : IEntityTypeConfiguration<TrackPlayHistoryEntity>
{
    public void Configure(EntityTypeBuilder<TrackPlayHistoryEntity> builder)
    {
        builder.ToTable("Aur_TrackPlayHistory");
        builder.HasKey(x => new { x.SourceId, x.TrackId });

        builder.HasIndex(x => x.PlayCount);
        builder.HasIndex(x => x.LastPlayedUtc);
    }
}
