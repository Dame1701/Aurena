// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.TypedIds;

namespace Aurena.Infrastructure.SmartPlaylists;

// One row per (track, genre). Mirrors Alb_AlbumGenre so a Genre rule compiles to an EXISTS subquery
// instead of forcing a single-genre column. Rebuilt from a track's pushed facets on every upsert.
internal sealed class TrackGenreEntity
{
    public string SourceId { get; set; } = string.Empty;
    public TrackId TrackId { get; set; }
    public string Genre { get; set; } = string.Empty;
}
