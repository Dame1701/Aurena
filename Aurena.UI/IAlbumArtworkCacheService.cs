// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.TypedIds;
using Avalonia.Media;

namespace Aurena.UI;

public interface IAlbumArtworkCacheService
{
    IImage? TryGetCachedImage(AlbumId albumId);
    IImage? GetArtworkImage(AlbumId albumId);
    void ReleaseImage(AlbumId albumId);
    void PreloadArtwork(AlbumId albumId, string artworkPath);
}