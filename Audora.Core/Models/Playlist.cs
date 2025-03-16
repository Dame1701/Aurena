// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.TypedIds;
using MessagePack;

namespace Audora.Core.Models;

[MessagePackObject(keyAsPropertyName: true)]
public sealed class Playlist : ITrackCollection
{
    public Playlist(string name)
    {
        Id = PlaylistId.Generate();
        Name = name;
    }

    // Required for EF core
    private Playlist()
    {
    }

    public Guid CollectionId => (Guid)Id;
    
    public PlaylistId Id { get; init; }
    
    public string Name { get; set; }
    
    public string Artist { get; set; }
    
    public List<Track> Tracks { get; init; } = [];

    public string? ArtworkPath { get; set; }
    
    public void UpdateTracks(IEnumerable<Track> tracks)
    {
        Tracks.Clear();
        Tracks.AddRange(tracks);
    }
}