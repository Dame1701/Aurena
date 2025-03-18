// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.TypedIds;
using MessagePack;

namespace Audora.Core.Models;

[MessagePackObject(keyAsPropertyName: true)]
public sealed class Track : IComparable<Track>
{
    public Track(string filePath)
    {
        Id = TrackId.Generate();
        FilePath = filePath;
    }
    
    // Required for EF core
    private Track()
    {
    }
    
    public TrackId Id { get; init; }

    public string Name { get; set; } = "Unknown";
    
    public int Index { get; set; }
    
    public TimeSpan Duration { get; set; }
    
    public string FilePath { get; set; }
    public int CompareTo(Track? other)
    {
        if (other == null)
        {
            return 1;
        }

        return Index.CompareTo(other.Index); 
    }
}