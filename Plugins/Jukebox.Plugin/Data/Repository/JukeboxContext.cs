// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Infrastructure.Data;
using Jukebox.Plugin.CompiledModels;
using Jukebox.Plugin.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace Jukebox.Plugin.Data.Repository;

public class JukeboxContext : DbContext
{
    public DbSet<JukeboxUser> Users => Set<JukeboxUser>();

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        if (options.IsConfigured)
        {
            return;
        }

        options.UseAudoraSqlite("__JukeboxPluginMigrationsHistory");
        options.UseModel(JukeboxContextModel.Instance);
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
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.ApplyUtcDateTimeConventions();
    }
}