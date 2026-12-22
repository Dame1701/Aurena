// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using Aurena.Core.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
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

        // The per-pool post-scan step choices, stored as a JSON object. The column default is "{}" (not "" —
        // an empty string is not valid JSON and would throw on deserialising a pre-existing row); HasDefaultValueSql
        // sets it as a raw store default so it bypasses the dictionary-typed default-value check. A value comparer
        // over the serialised form lets EF snapshot/detect changes on a mutable dictionary.
        var stepsComparer = new ValueComparer<Dictionary<string, bool>>(
            (a, b) => JsonSerializer.Serialize(a, JsonSerializerOptions.Default)
                      == JsonSerializer.Serialize(b, JsonSerializerOptions.Default),
            v => JsonSerializer.Serialize(v, JsonSerializerOptions.Default).GetHashCode(),
            v => JsonSerializer.Deserialize<Dictionary<string, bool>>(
                     JsonSerializer.Serialize(v, JsonSerializerOptions.Default), JsonSerializerOptions.Default)
                 ?? new Dictionary<string, bool>());
        builder.Property(x => x.PostScanSteps)
            .HasConversion(
                v => JsonSerializer.Serialize(v, JsonSerializerOptions.Default),
                v => JsonSerializer.Deserialize<Dictionary<string, bool>>(v, JsonSerializerOptions.Default)
                     ?? new Dictionary<string, bool>())
            .IsRequired()
            .HasDefaultValueSql("'{}'")
            .Metadata.SetValueComparer(stepsComparer);

        // Stored by name so the kind set can grow without renumbering. The column default backfills pre-Kind
        // rows (all local folders) to LocalFolder, but ValueGeneratedNever keeps EF writing the real value on
        // insert — without it HasDefaultValue makes Kind store-generated, and a non-default kind (Smb/Nfs)
        // whose CLR value EF mistakes for the sentinel is silently dropped back to the column default.
        builder.Property(x => x.Kind)
            .HasConversion<string>()
            .HasDefaultValue(PoolKind.LocalFolder)
            .ValueGeneratedNever();

        builder.ToTable("Aud_MediaPool");
    }
}