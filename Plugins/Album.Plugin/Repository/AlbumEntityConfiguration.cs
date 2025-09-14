// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Album.Plugin.Repository;

internal class AlbumEntityConfiguration : IEntityTypeConfiguration<Audora.Core.Models.Album>
{
    public void Configure(EntityTypeBuilder<Audora.Core.Models.Album> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        
        builder.Ignore(x => x.OrderedTracks);
        
        builder.HasMany(x => x.Tracks).WithOne().IsRequired();
    }
}