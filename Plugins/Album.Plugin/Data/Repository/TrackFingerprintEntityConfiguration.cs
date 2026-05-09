// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Data.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Album.Plugin.Data.Repository;

public class TrackFingerprintEntityConfiguration : IEntityTypeConfiguration<TrackFingerprint>
{
    public void Configure(EntityTypeBuilder<TrackFingerprint> builder)
    {
        builder.ToTable("Tgr_TrackFingerprint");
        builder.HasKey(f => f.Id);
        builder.HasIndex(f => f.TrackId).IsUnique();
    }
}