// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.TypedIds;

namespace Aurena.Core.SmartPlaylists;

// The cross-cutting gateway to per-track play history (play count + last played), keyed by
// (SourceId, TrackId) so any plugin's tracks accrue history without owning a schema. Mirrors
// IRatingService. Feeds the PlayCount and LastPlayed facets the smart-playlist engine joins.
public interface IPlayHistoryService
{
    int GetPlayCount(string sourceId, TrackId trackId);

    DateTime? GetLastPlayed(string sourceId, TrackId trackId);

    Task RecordPlayAsync(string sourceId, TrackId trackId);

    Task LoadAsync();
}
