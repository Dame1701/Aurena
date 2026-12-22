// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TrackIndex;
using Aurena.Core.TypedIds;

namespace Playlists.Plugin.SmartPlaylists;

// The flat row the engine projects each candidate track into: the facet columns plus the rating and
// play-history facets pulled in by LEFT JOIN from the kernel's TrackRating / Idx_TrackPlayHistory tables.
// Rules and sorts are expressed over this shape. Genres are not a column here — a Genre rule is an EXISTS
// subquery over Idx_TrackGenre keyed by (SourceId, TrackId).
internal sealed class TrackQueryRow
{
    public SourceId SourceId { get; set; }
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