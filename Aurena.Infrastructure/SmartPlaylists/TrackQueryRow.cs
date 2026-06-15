// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.SmartPlaylists;
using Aurena.Core.TypedIds;

namespace Aurena.Infrastructure.SmartPlaylists;

// The flat row the engine projects each candidate track into: the index columns plus the cross-cutting
// rating/play-history facets pulled in by LEFT JOIN. Rules and sorts are expressed over this shape.
// Genres are not a column here — a Genre rule is an EXISTS subquery over Aur_TrackGenre keyed by
// (SourceId, TrackId).
internal sealed class TrackQueryRow
{
    public string SourceId { get; set; } = string.Empty;
    public TrackId TrackId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string AlbumName { get; set; } = string.Empty;
    public string ArtistName { get; set; } = string.Empty;
    public long DurationTicks { get; set; }
    public DateTime DateAddedUtc { get; set; }
    public TrackType TrackType { get; set; }
    public int Rating { get; set; }
    public int PlayCount { get; set; }
    public DateTime? LastPlayedUtc { get; set; }
}
