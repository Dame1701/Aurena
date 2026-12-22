// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core.Models;

// An immutable point-in-time view of one favourite, handed out by IFavouriteService.GetFavourites so a
// caller (the Subsonic getStarred endpoint) can enumerate favourites and stamp the "starred" time without
// touching the live cache.
public readonly record struct TrackFavouriteSnapshot(SourceId SourceId, TrackId TrackId, DateTime AddedUtc);