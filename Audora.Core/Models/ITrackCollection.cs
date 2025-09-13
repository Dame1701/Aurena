// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;

namespace Audora.Core.Models;

[Union(1, typeof(Album))]
[Union(2, typeof(Playlist))]
public interface ITrackCollection
{
    Guid CollectionId { get; }
    
    string Name { get; }

    string Artist { get; }
    
    string? ArtworkPath { get; }

    List<Track> OrderedTracks { get; }
}