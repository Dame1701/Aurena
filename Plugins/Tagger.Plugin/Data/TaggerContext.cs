// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using Tagger.Plugin.Models;

namespace Tagger.Plugin.Data;

public class TaggerContext : DbContext
{
    public DbSet<TrackFingerprint> TrackFingerprints => Set<TrackFingerprint>();

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        options.UseSqlite("Data Source=audora-datastore.db",
            b => b.MigrationsHistoryTable("__TaggerPluginMigrationsHistory"));
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TrackFingerprint>(e =>
        {
            e.ToTable("Tgr_TrackFingerprint");
            e.HasKey(f => f.Id);
            e.HasIndex(f => f.TrackId).IsUnique();
        });
    }
}
