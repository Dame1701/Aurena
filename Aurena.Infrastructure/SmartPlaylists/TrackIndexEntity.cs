// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.SmartPlaylists;
using Aurena.Core.TypedIds;

namespace Aurena.Infrastructure.SmartPlaylists;

// One row per track in the denormalised facet read model. Holds only the slow-changing descriptive
// facts a plugin pushes; fast-changing cross-cutting facets (rating, play history) live in their own
// tables in this same context and are joined at query time. Genres are multi-valued and live in
// TrackGenreEntity.
internal sealed class TrackIndexEntity
{
    public string SourceId { get; set; } = string.Empty;
    public TrackId TrackId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string AlbumName { get; set; } = string.Empty;
    public string ArtistName { get; set; } = string.Empty;

    // The source key for the artist, kept alongside the denormalized ArtistName so a future artist rename
    // can refresh the affected rows by id. Empty for sources without an artist table.
    public ArtistId ArtistId { get; set; }
    public long DurationTicks { get; set; }
    public DateTime DateAddedUtc { get; set; }
    public TrackType TrackType { get; set; }
}
