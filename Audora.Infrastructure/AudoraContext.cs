// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core;
using Audora.Core.Models;
using Audora.Infrastructure.EntityConfiguration;
using Microsoft.EntityFrameworkCore;

namespace Audora.Infrastructure;

public class AudoraContext : DbContext
{
    public DbSet<MediaPool> MediaPools => Set<MediaPool>();

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        Directory.CreateDirectory(AudoraPaths.DataDirectory);
        options.UseSqlite($"Data Source={AudoraPaths.DatabasePath}", b =>
        {
            b.MigrationsHistoryTable("__AudoraMigrationsHistory");
            b.MigrationsAssembly("Audora");
        });
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new MediaPoolEntityConfiguration());
    }
}