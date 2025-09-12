// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.TypedIds;
using Avalonia.Media;

namespace Audora.Interfaces;

public interface IAlbumArtworkCacheService
{
    IImage? GetArtworkImage(AlbumId albumId);
    void ReleaseImage(AlbumId albumId);
}