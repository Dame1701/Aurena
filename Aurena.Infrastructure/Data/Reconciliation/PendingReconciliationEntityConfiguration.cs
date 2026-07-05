// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aurena.Infrastructure.Data.Reconciliation;

internal sealed class PendingReconciliationEntityConfiguration : IEntityTypeConfiguration<PendingReconciliation>
{
    public void Configure(EntityTypeBuilder<PendingReconciliation> builder)
    {
        builder.ToTable("Aur_PendingReconciliation");
        builder.HasKey(x => x.Id);

        // One pending entry per (Kind, TargetId): re-queuing the same target is idempotent.
        builder.HasIndex(x => new
        {
            x.Kind,
            x.TargetId
        }).IsUnique();
    }
}