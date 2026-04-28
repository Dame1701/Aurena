// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Album.Plugin.Services;

public interface IArtworkService
{
    Task RetrieveAllArtwork(CancellationToken cancellationToken = default);

    Task<bool> GetArtwork(Models.Album album, CancellationToken cancellationToken = default);
}