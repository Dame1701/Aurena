// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aurena.Infrastructure.Data.EntityConfiguration;

internal class PlayQueueEntryEntityConfiguration : IEntityTypeConfiguration<PlayQueueEntry>
{
    public void Configure(EntityTypeBuilder<PlayQueueEntry> builder)
    {
        // The SourceId/TrackId <-> Guid conversions are registered globally in AurenaContext.ConfigureConventions.
        builder.HasKey(x => x.EntryId);
        builder.ToTable("Aud_PlayQueueEntry");
    }
}
