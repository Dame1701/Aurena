// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using Audora.Core.TypedIds;

namespace Audora.Core;

public interface ITrackStore
{
    /// <summary>
    ///     Returns the resident summary for a collection (header/artwork), which may not have its
    ///     tracks loaded. Cheap and synchronous. Use <see cref="GetHydratedItemAsync" /> when the
    ///     tracks are needed.
    /// </summary>
    TrackCollection? GetItem(Guid id);

    /// <summary>
    ///     Returns the collection with its tracks loaded, fetching them on demand if the resident
    ///     copy is a track-less summary. The single source of track hydration shared by album open,
    ///     web/remote browse and playback, jukebox and Subsonic. Returns null if the collection is
    ///     not owned by this store.
    /// </summary>
    Task<TrackCollection?> GetHydratedItemAsync(Guid id);

    /// <summary>
    ///     Returns the resolved absolute file path for a track, or null if unknown.
    /// </summary>
    string? ResolveTrackFilePath(TrackId trackId);
}