// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.TypedIds;

namespace Audora.Core.Models;

// A single track's star rating. Cross-cutting: keyed by the owning source plus the
// track id so any plugin's tracks can be rated without per-plugin schema changes.
public sealed class TrackRating
{
    public string SourceId { get; set; } = string.Empty;
    public TrackId TrackId { get; set; }
    public int Rating { get; set; }
    public DateTime UpdatedUtc { get; set; }
}
