// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;

namespace Audora.Core.Models;

[MessagePackObject(keyAsPropertyName: true)]
public class TrackCollection
{
    public virtual Guid CollectionId { get; set; }
    
    public virtual string Name { get; set; }

    public virtual string Artist { get; set; }
    
    public virtual string? ArtworkPath { get; set; }

    public virtual List<Track> OrderedTracks { get; set; }
}