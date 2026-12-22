// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core;

// The single gateway to track ratings. Ratings are cached in memory and keyed by
// (SourceId, TrackId) so any plugin can rate its tracks without owning a schema.
// A rating of 0 means unrated and is stored as the absence of a row.
public interface IRatingService
{
    int GetRating(SourceId sourceId, TrackId trackId);

    Task SetRatingAsync(SourceId sourceId, TrackId trackId, int rating);

    Task LoadAsync();
}