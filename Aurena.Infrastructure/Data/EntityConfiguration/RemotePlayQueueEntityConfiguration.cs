// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aurena.Infrastructure.Data.EntityConfiguration;

internal class RemotePlayQueueEntityConfiguration : IEntityTypeConfiguration<RemotePlayQueue>
{
    public void Configure(EntityTypeBuilder<RemotePlayQueue> builder)
    {
        builder.HasKey(x => x.Username);
        builder.ToTable("Aud_RemotePlayQueue");
    }
}