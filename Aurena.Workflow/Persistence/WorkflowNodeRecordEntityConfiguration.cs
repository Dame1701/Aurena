// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aurena.Workflow.Persistence;

internal sealed class WorkflowNodeRecordEntityConfiguration : IEntityTypeConfiguration<WorkflowNodeRecord>
{
    public void Configure(EntityTypeBuilder<WorkflowNodeRecord> builder)
    {
        builder.ToTable("Wf_Node");

        // A node has no identity outside its workflow, so the position IS its key (§ typed-ids discussion):
        // no separate NodeId — the (workflow, index) pair identifies the row and encodes execution order.
        builder.HasKey(n => new
        {
            n.WorkflowId,
            n.NodeIndex
        });

        builder.Property(n => n.LogicalName).IsRequired();
        builder.Property(n => n.ParametersJson).IsRequired();
        builder.Property(n => n.State).HasConversion<string>().IsRequired();
    }
}