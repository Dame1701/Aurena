// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Playlists.Plugin.Data.Models;

namespace Playlists.Plugin.Data.Repository;

internal class PlaylistTrackEntityConfiguration : IEntityTypeConfiguration<PlaylistTrack>
{
    public void Configure(EntityTypeBuilder<PlaylistTrack> builder)
    {
        builder.HasKey(a => a.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.ToTable("Pls_PlaylistTrack");

        // Cross-playlist track removal (RemoveTracksFromAllPlaylistsAsync) filters on TrackId; without this
        // index that is a full table scan over every playlist's tracks.
        builder.HasIndex(x => x.TrackId);

        builder.Ignore(pt => pt.RowTrack);
    }
}