// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using Audora.Infrastructure.Data;
using Audora.Infrastructure.EntityConfiguration;
using Microsoft.EntityFrameworkCore;

namespace Audora.Infrastructure;

public class AudoraContext : DbContext
{
    public DbSet<MediaPool> MediaPools => Set<MediaPool>();

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        if (options.IsConfigured)
        {
            return;
        }

        options.UseAudoraSqlite("__AudoraMigrationsHistory", migrationsAssembly: "Audora");
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new MediaPoolEntityConfiguration());
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.ApplyUtcDateTimeConventions();
    }
}