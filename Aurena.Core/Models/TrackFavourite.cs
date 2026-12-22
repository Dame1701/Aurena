// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core.Models;

// A single track marked as a favourite ("loved"). Cross-cutting like TrackRating: keyed by the owning
// source plus the track id so any plugin's tracks can be favourited without per-plugin schema changes.
// The row's presence *is* the favourite — there is no "unfavourite" value, only the absence of a row.
public sealed class TrackFavourite
{
    public SourceId SourceId { get; set; }
    public TrackId TrackId { get; set; }
    public DateTime AddedUtc { get; set; }
}