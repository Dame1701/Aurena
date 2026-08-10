// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Artwork;

internal interface IArtworkService
{
    Task RetrieveAllArtwork(IProgress<ArtworkScanProgress>? progress = null,
        CancellationToken cancellationToken = default);

    Task<bool> GetArtwork(Models.Album album, CancellationToken cancellationToken = default);
}