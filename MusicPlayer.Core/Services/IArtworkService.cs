// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.Services;

public interface IArtworkService
{
    void AddArtworkPath(string albumDirectory, string albumArtworkPath);
    
    Task RetrieveAllArtwork();
    
    Task<bool> GetArtwork(Album album);
}