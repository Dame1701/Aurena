// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.TypedIds;

namespace Playlists.Plugin.SmartPlaylists;

// The cross-cutting gateway to per-track play history (play count + last played), keyed by
// (SourceId, TrackId) so any plugin's tracks accrue history without owning a schema. Mirrors
// IRatingService. Feeds the PlayCount and LastPlayed facets the smart-playlist engine joins.
internal interface IPlayHistoryService
{
    int GetPlayCount(SourceId sourceId, TrackId trackId);

    DateTime? GetLastPlayed(SourceId sourceId, TrackId trackId);

    Task RecordPlayAsync(SourceId sourceId, TrackId trackId);

    Task LoadAsync();
}