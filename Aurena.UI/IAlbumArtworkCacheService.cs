// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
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