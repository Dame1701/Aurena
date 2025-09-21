// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Audora.Core.Models;

public interface ITrackCollection
{
    Guid CollectionId { get; }
    
    string Name { get; }

    string Artist { get; }
    
    string? ArtworkPath { get; }

    List<Track> OrderedTracks { get; }
}