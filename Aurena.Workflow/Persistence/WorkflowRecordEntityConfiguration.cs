// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aurena.Workflow.Persistence;

internal sealed class WorkflowRecordEntityConfiguration : IEntityTypeConfiguration<WorkflowRecord>
{
    public void Configure(EntityTypeBuilder<WorkflowRecord> builder)
    {
        builder.ToTable("Wf_Workflow");
        builder.HasKey(w => w.Id);
        builder.Property(w => w.Id).ValueGeneratedNever();

        builder.Property(w => w.Kind).IsRequired();

        // Deliberately un-indexed and never filtered on in SQL: origin is matched by the submitter against the
        // handful of in-flight workflows, not queried across history (§18.3 — attribution, not a routing key).
        builder.Property(w => w.Origin);
        builder.Property(w => w.State).HasConversion<string>().IsRequired();
        builder.Property(w => w.Access).HasConversion<string>().IsRequired();
        builder.Property(w => w.ExclusiveResourceKey);

        // The scheduler picks up not-yet-terminal workflows in submission order (§8), and recovery scans
        // the same set at launch (§11) — so index the drain key.
        builder.HasIndex(w => new
        {
            w.State,
            w.CreatedAtUtc
        });

        // The Workflows tab reads the newest finished workflows back at launch and trims the tail beyond its
        // retention limit; both walk this order.
        builder.HasIndex(w => w.FinishedAtUtc);

        builder
            .HasMany(w => w.Nodes)
            .WithOne()
            .HasForeignKey(n => n.WorkflowId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}