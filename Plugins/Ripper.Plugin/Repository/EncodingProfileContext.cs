// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using Ripper.Plugin.Models;

namespace Ripper.Plugin.Repository;

public class EncodingProfileContext : DbContext
{
    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        options.UseSqlite("Data Source=audora-datastore.db",
            b => b.MigrationsHistoryTable("__RipperPluginMigrationsHistory"));
    }

    public DbSet<EncodingProfile> EncodingProfiles => Set<EncodingProfile>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<EncodingProfile>(e =>
        {
            e.HasKey(p => p.Id);
            e.ToTable("Rip_EncodingProfile");
            e.Property(p => p.Name).IsRequired();
            e.Property(p => p.Format).HasConversion<string>();
            e.Property(p => p.Data).IsRequired();
        });
    }
}
