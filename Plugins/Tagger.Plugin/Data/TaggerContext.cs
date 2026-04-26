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
        options.UseSqlite("Data Source=tagger-datastore.db",
            b => b.MigrationsHistoryTable("__TaggerPluginMigrationsHistory"));
    }
}
