// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.TypedIds;

namespace Audora.Core;

// The single gateway to track ratings. Ratings are cached in memory and keyed by
// (SourceId, TrackId) so any plugin can rate its tracks without owning a schema.
// A rating of 0 means unrated and is stored as the absence of a row.
public interface IRatingService
{
    int GetRating(string sourceId, TrackId trackId);

    Task SetRatingAsync(string sourceId, TrackId trackId, int rating);

    Task LoadAsync();
}
