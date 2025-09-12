// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.TypedIds;

namespace Audora.Interfaces;

public class AlbumIdAndService(IAlbumArtworkCacheService albumArtworkCache, AlbumId albumId)
{
    public IAlbumArtworkCacheService AlbumArtworkCacheService { get; } = albumArtworkCache;

    public AlbumId AlbumId { get; } = albumId;
}