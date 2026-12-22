// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Tracks;
using Aurena.Core.TypedIds;
using Aurena.UI;

namespace Albums.Plugin.Search;

// Supplies album cover art to global-search grid tiles. Claims only ids this plugin's resident library owns
// (so retro collections and podcast feeds fall through to the placeholder backing), then hands back the same
// AlbumId + cache pair the Albums tab uses — so a search tile decodes, fades in and shares cached bitmaps
// exactly like the grid, rather than re-loading its own copy.
internal sealed class AlbumSearchTileArtworkResolver(
    IAlbumArtworkCacheService artworkCache,
    AlbumTrackStore trackStore) : ISearchTileArtworkResolver
{
    public AlbumIdAndService? Resolve(Guid collectionId)
        => trackStore.GetItem(collectionId) is not null
            ? new AlbumIdAndService(artworkCache, (AlbumId)collectionId)
            : null;
}