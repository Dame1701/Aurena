// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aurena.Infrastructure.Retry;

internal sealed class PendingRetryEntityConfiguration : IEntityTypeConfiguration<PendingRetry>
{
    public void Configure(EntityTypeBuilder<PendingRetry> builder)
    {
        builder.ToTable("Aur_PendingRetry");
        builder.HasKey(x => x.Id);

        // One pending entry per (Kind, TargetId): re-queuing the same target is idempotent.
        builder.HasIndex(x => new { x.Kind, x.TargetId }).IsUnique();
    }
}
