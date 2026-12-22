// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;

namespace Aurena.Core;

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
}