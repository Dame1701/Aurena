// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Tracks;
using Aurena.Core.TypedIds;
using Aurena.UI;

namespace Album.Plugin.Search;

// Supplies album cover art to global-search grid tiles. Claims only ids this plugin's resident library owns
// (so retro collections and podcast feeds fall through to the placeholder backing), then hands back the same
// AlbumId + cache pair the Albums tab uses — so a search tile decodes, fades in and shares cached bitmaps
// exactly like the grid, rather than re-loading its own copy.
internal sealed class AlbumSearchTileArtworkResolver(
    IAlbumArtworkCacheService artworkCache, AlbumTrackStore trackStore) : ISearchTileArtworkResolver
{
    public AlbumIdAndService? Resolve(Guid collectionId)
        => trackStore.GetItem(collectionId) is not null
            ? new AlbumIdAndService(artworkCache, (AlbumId)collectionId)
            : null;
}
