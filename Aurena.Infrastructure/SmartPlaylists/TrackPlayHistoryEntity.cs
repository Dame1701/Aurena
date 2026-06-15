// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.TypedIds;

namespace Aurena.Infrastructure.SmartPlaylists;

// Cross-cutting per-track play history, keyed by (SourceId, TrackId) like ratings. Written by the host
// play-recorder; joined to the facet index to supply the PlayCount and LastPlayed query properties.
internal sealed class TrackPlayHistoryEntity
{
    public string SourceId { get; set; } = string.Empty;
    public TrackId TrackId { get; set; }
    public int PlayCount { get; set; }
    public DateTime LastPlayedUtc { get; set; }
}
