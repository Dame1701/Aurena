// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using Audora.Core.TypedIds;
using MessagePack;

namespace Playlist.Plugin.Models;

[MessagePackObject(keyAsPropertyName: true)]
public sealed class PlaylistTrack
{
    public PlaylistTrack(Track track)
    {
        Id = PlaylistTrackId.Generate();
        Track = track;
    }
    
    // Required for EF core
#pragma warning disable CS8618
    private PlaylistTrack()
    {
    }
#pragma warning restore CS8618
    
    public PlaylistTrackId Id { get; init; }
    
    public Track Track { get; init; }
    
    public int Index { get; set; }
}