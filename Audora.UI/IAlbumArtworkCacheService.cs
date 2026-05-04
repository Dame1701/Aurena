// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.TypedIds;
using Avalonia.Media;

namespace Audora.UI;

public interface IAlbumArtworkCacheService
{
    IImage? TryGetCachedImage(AlbumId albumId);
    IImage? GetArtworkImage(AlbumId albumId);
    void ReleaseImage(AlbumId albumId);
    void PreloadArtwork(AlbumId albumId, string artworkPath);
}