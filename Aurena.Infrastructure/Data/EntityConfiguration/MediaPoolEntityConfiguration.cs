// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aurena.Infrastructure.Data.EntityConfiguration;

internal class MediaPoolEntityConfiguration : IEntityTypeConfiguration<MediaPool>
{
    public void Configure(EntityTypeBuilder<MediaPool> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        // Existing pools predate these columns: ScanFiles backfills to true (a plain scan is always wanted),
        // AnalyseLoudness stays null (== "not chosen yet", so the Scan tab picks the audio-based default until
        // the user sets it explicitly).
        builder.Property(x => x.ScanFiles).HasDefaultValue(true);

        builder.ToTable("Aud_MediaPool");
    }
}