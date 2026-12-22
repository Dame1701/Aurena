// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Scrobbling.Plugin.Data.Models;
#if !EF_TOOLING
using Scrobbling.Plugin.CompiledModels;
#endif

namespace Scrobbling.Plugin.Data.Repository;

internal class ScrobbleContext : DbContext
{
    public ScrobbleContext()
    {
    }

    public ScrobbleContext(DbContextOptions<ScrobbleContext> options) : base(options)
    {
    }

    public DbSet<PendingListen> PendingListens => Set<PendingListen>();

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        if (options.IsConfigured)
        {
            return;
        }

        options.UseAurenaSqlite("__ScrobblingPluginMigrationsHistory");
#if !EF_TOOLING
        options.UseModel(ScrobbleContextModel.Instance);
#endif
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new PendingListenEntityConfiguration());
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.ApplyUtcDateTimeConventions();
    }
}