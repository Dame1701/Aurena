// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core.Models;

// A single track's star rating. Cross-cutting: keyed by the owning source plus the
// track id so any plugin's tracks can be rated without per-plugin schema changes.
public sealed class TrackRating
{
    public SourceId SourceId { get; set; }
    public TrackId TrackId { get; set; }
    public int Rating { get; set; }
    public DateTime UpdatedUtc { get; set; }
}