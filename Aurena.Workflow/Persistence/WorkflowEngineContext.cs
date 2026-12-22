// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Aurena.Workflow.Persistence;

/// <summary>
///     The workflow engine's own SQLite context (§11) — separate tables on the shared Aurena database, kept
///     out of the kernel <c>AurenaContext</c> so Core does not bloat with engine concerns. Two tables:
///     <see cref="Workflows" /> (workflow-level def+status) and <see cref="Nodes" /> (per-node def+status).
/// </summary>
internal sealed class WorkflowEngineContext : DbContext
{
    public WorkflowEngineContext()
    {
    }

    public WorkflowEngineContext(DbContextOptions<WorkflowEngineContext> options) : base(options)
    {
    }

    public DbSet<WorkflowRecord> Workflows => Set<WorkflowRecord>();

    public DbSet<WorkflowNodeRecord> Nodes => Set<WorkflowNodeRecord>();

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        if (options.IsConfigured)
        {
            return;
        }

        options.UseAurenaSqlite("__WorkflowEngineMigrationsHistory");
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new WorkflowRecordEntityConfiguration());
        modelBuilder.ApplyConfiguration(new WorkflowNodeRecordEntityConfiguration());
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder
            .Properties<WorkflowId>()
            .HaveConversion<WorkflowIdValueConverter>();
        configurationBuilder.ApplyUtcDateTimeConventions();
    }
}