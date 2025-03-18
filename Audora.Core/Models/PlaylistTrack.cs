// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.TypedIds;
using MessagePack;

namespace Audora.Core.Models;

[MessagePackObject(keyAsPropertyName: true)]
public sealed class PlaylistTrack
{
    public PlaylistTrack(Track track)
    {
        Id = PlaylistTrackId.Generate();
        Track = track;
    }
    
    // Required for EF core
    private PlaylistTrack()
    {
    }
    
    public PlaylistTrackId Id { get; init; }
    
    public Track Track { get; init; }
    
    public int Index { get; set; }
}