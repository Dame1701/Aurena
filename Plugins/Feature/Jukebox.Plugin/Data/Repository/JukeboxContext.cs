// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Infrastructure.Data;
using Jukebox.Plugin.CompiledModels;
using Jukebox.Plugin.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace Jukebox.Plugin.Data.Repository;

internal class JukeboxContext : DbContext
{
    public JukeboxContext()
    {
    }

    // Lets tests inject a SQLite in-memory connection; the app keeps using the default path below.
    public JukeboxContext(DbContextOptions<JukeboxContext> options) : base(options)
    {
    }

    internal DbSet<JukeboxUser> Users => Set<JukeboxUser>();
    internal DbSet<JukeboxQueueEntry> QueueEntries => Set<JukeboxQueueEntry>();

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        if (options.IsConfigured)
        {
            return;
        }

        options.UseAurenaSqlite("__JukeboxPluginMigrationsHistory");
#if !EF_TOOLING
        options.UseModel(JukeboxContextModel.Instance);
#endif
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<JukeboxUser>(e =>
        {
            e.ToTable("Jkb_User");
            e.HasKey(u => u.Id);
            e.HasIndex(u => u.Email).IsUnique();
            e.HasIndex(u => u.Token).IsUnique();
        });

        modelBuilder.Entity<JukeboxQueueEntry>(e =>
        {
            e.ToTable("Jkb_QueueEntry");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Position);
        });
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.ApplyUtcDateTimeConventions();
    }
}