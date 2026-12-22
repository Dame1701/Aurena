// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;

namespace RetroFormats.Plugin.Library;

// The retro library's hook into the shared collection-hydration seam used by remote browse/play (and
// jukebox/Subsonic). Album keeps a resident summary cache for cheap GetItem; retro has neither resident
// summaries nor per-collection artwork, so GetItem is a no-op and ownership is decided purely by whether
// a retro collection with the given id exists when hydrated. Reuses RetroCollectionLoader so the
// hydrate-and-wrap logic stays identical to the desktop open/search-result paths.
internal sealed class RetroTrackStore(RetroCollectionLoader loader) : ITrackStore
{
    // Retro holds no resident track-less summary and exposes no IArtworkCollection, so there is nothing
    // to serve synchronously — the artwork endpoint simply falls back to the type icon.
    public TrackCollection? GetItem(Guid id) => null;

    // Returns the collection with its subsongs loaded, or null when no retro collection owns this id
    // (which is how the remote handlers route the request to the store that does). The loader applies
    // the same min-duration filter and playing-track exemption the desktop open path uses.
    public async Task<TrackCollection?> GetHydratedItemAsync(Guid id)
        => await loader.LoadAsync((RetroCollectionId)id);
}