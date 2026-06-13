// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.TypedIds;

namespace Aurena.UI;

public class AlbumIdAndService(IAlbumArtworkCacheService albumArtworkCache, AlbumId albumId)
{
    public IAlbumArtworkCacheService AlbumArtworkCacheService { get; } = albumArtworkCache;

    public AlbumId AlbumId { get; } = albumId;
}