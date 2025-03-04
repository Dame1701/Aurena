// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;

namespace Audora.Core.Services;

public interface IArtworkService
{
    void AddArtworkPath(string albumDirectory, string albumArtworkPath);
    
    Task RetrieveAllArtwork();
    
    Task<bool> GetArtwork(Album album);
}