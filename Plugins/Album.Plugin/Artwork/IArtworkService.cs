// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Artwork;

internal interface IArtworkService
{
    Task RetrieveAllArtwork(IProgress<ArtworkScanProgress>? progress = null,
        CancellationToken cancellationToken = default);

    Task<bool> GetArtwork(Models.Album album, CancellationToken cancellationToken = default);
}