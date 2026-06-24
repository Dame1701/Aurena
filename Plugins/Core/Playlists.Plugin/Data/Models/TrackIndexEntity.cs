// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.SmartPlaylists;
using Aurena.Core.TypedIds;

namespace Playlists.Plugin.Data.Models;

// One row per track in the denormalised facet read model. Holds the slow-changing descriptive facts a
// plugin pushes, plus Rating denormalised in from the kernel rating store (see below). Play history is a
// fast-changing facet that lives in TrackPlayHistoryEntity in this same context and is joined at query
// time. Genres are multi-valued and live in TrackGenreEntity.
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

    // The track's rating (0 = unrated), denormalised in from the kernel's TrackRating store. The source of
    // truth stays IRatingService/TrackRating in the kernel context; this is a query facet kept in step by
    // RatingFacetSync (on TrackRatingChangedEvent) and seeded from IRatingService when a row is upserted.
    // It lives here, not in TrackFacets, because rating is fast-changing and cross-cutting — not something
    // a track-owning plugin pushes — and because TrackRating is in a different DbContext, so it cannot be
    // SQL-joined at query time.
    public int Rating { get; set; }
}