// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;

namespace MusicPlayer.Core.Models;

[MessagePackObject(keyAsPropertyName: true)]
public sealed class Track
{
    public Track(string filePath)
    {
        Id = Guid.NewGuid();
        FilePath = filePath;
    }
    
    // Required for EF core
    private Track()
    {
    }
    
    public Guid Id { get; init; }

    public string Name { get; set; } = "Unknown";
    
    public int Index { get; set; }
    
    public TimeSpan Duration { get; set; }
    
    public string FilePath { get; set; }
}