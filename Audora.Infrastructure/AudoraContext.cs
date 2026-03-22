// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using Audora.Infrastructure.EntityConfiguration;
using Microsoft.EntityFrameworkCore;

namespace Audora.Infrastructure;

public class AudoraContext : DbContext
{
    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        options.UseSqlite("Data Source=audora-datastore.db", b =>
        {
            b.MigrationsHistoryTable("__AudoraMigrationsHistory");
            b.MigrationsAssembly("Audora");
        });
    }

    public DbSet<MediaPool> MediaPools => Set<MediaPool>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new MediaPoolEntityConfiguration());
    }
}
