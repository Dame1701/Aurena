// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Aurena.Core.TypedIds;

namespace Aurena.Core;

// The single gateway to track favourites ("loves"). Favourites are cached in memory and keyed by
// (SourceId, TrackId) so any plugin can favourite its tracks without owning a schema. A track is either
// favourited or not — the favourite is stored as the presence of a row, so clearing it deletes the row.
public interface IFavouriteService
{
    bool IsFavourite(SourceId sourceId, TrackId trackId);

    // Every current favourite, for callers that enumerate rather than probe (e.g. Subsonic getStarred).
    IReadOnlyList<TrackFavouriteSnapshot> GetFavourites();

    Task SetFavouriteAsync(SourceId sourceId, TrackId trackId, bool favourite);

    Task LoadAsync();
}