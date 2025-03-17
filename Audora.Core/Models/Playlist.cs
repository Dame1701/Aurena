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

    public string Artist { get; set; } = string.Empty;

    public List<Track> Tracks
    {
        get
        {
            return PlaylistTracks.Select(x =>
                    new Track(x.Track.FilePath)
                    {
                        Id = x.Track.Id,
                        Name = x.Track.Name,
                        Index = x.Track.Index,
                        Duration = x.Track.Duration
                    })
                .ToList();
        }
    }

    public List<PlaylistTrack> PlaylistTracks { get; init; } = [];

    public string? ArtworkPath { get; set; }
}