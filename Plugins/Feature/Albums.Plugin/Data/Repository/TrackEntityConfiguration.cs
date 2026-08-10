// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Albums.Plugin.Data.Repository;

internal class TrackEntityConfiguration : IEntityTypeConfiguration<AlbumTrack>
{
    public void Configure(EntityTypeBuilder<AlbumTrack> builder)
    {
        builder.HasKey(a => a.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.ToTable("Alb_AlbumTrack");
        builder.Property(x => x.MediaPoolId).IsRequired();
        builder.Ignore(x => x.Sidecar);
        builder.Ignore(x => x.SubsongIndex);
        builder.Ignore(x => x.Rating);
        builder.Ignore(x => x.Loudness);
        // Hydrated from the parent album on resolve, not persisted on the track row.
        builder.Ignore(x => x.AlbumName);
        builder.Ignore(x => x.ArtistName);
    }
}