// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core.TrackIndex;

// One row per track in the kernel facet read model — the descriptive, slow-changing facts a track-owning
// plugin pushes (via ITrackFacets/TrackFacets), mapped by the kernel DbContext alongside TrackRating. A
// Core POCO like TrackRating: EF-agnostic, no persistence attributes. Genres are multi-valued
// (TrackGenreRow) and play history is fast-changing (TrackPlayHistoryRow); both correlate on
// (SourceId, TrackId). Rating is NOT a column here — it lives in the kernel TrackRating store and is
// joined at query time, now that both sit in the same context.
public sealed class TrackFacetRow
{
    public SourceId SourceId { get; set; }
    public TrackId TrackId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string AlbumName { get; set; } = string.Empty;
    public string ArtistName { get; set; } = string.Empty;

    // The source key for the artist, kept alongside the denormalised ArtistName so a future artist rename
    // can refresh the affected rows by id. Empty for sources without an artist table.
    public ArtistId ArtistId { get; set; }
    public long DurationTicks { get; set; }
    public DateTime DateAddedUtc { get; set; }
    public TrackType TrackType { get; set; }
}