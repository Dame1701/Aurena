// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.CompiledModels;
using AudioTransformation.Plugin.Data.Models;
using Aurena.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AudioTransformation.Plugin.Data.Repository;

internal class EncodingProfileContext : DbContext
{
    public EncodingProfileContext()
    {
    }

    // Lets tests inject a SQLite in-memory connection; the app keeps using the default path below.
    public EncodingProfileContext(DbContextOptions<EncodingProfileContext> options) : base(options)
    {
    }

    public DbSet<EncodingProfile> EncodingProfiles => Set<EncodingProfile>();

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        if (options.IsConfigured)
        {
            return;
        }

        options.UseAurenaSqlite("__AudioTransformationPluginMigrationsHistory");
        options.UseModel(EncodingProfileContextModel.Instance);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<EncodingProfile>(e =>
        {
            e.HasKey(p => p.Id);
            e.ToTable("Atf_EncodingProfile");
            e.Property(p => p.Name).IsRequired();
            e.Property(p => p.Format).HasConversion<string>();
            e.Property(p => p.Data).IsRequired();
        });
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.ApplyUtcDateTimeConventions();
    }
}