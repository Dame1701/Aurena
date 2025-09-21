// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core;
using Audora.Core.Models;
using Audora.Core.TypedIds;
using MessagePack;

namespace Podcast.Plugin.Models;

[MessagePackObject(keyAsPropertyName: true)]
public sealed class Podcast : TrackCollection
{
    public Podcast(string name, string artist, uint disc, uint year, string directoryPath)
    {
        Id = AlbumId.Generate();
        Name = name;
        Artist = artist;
        Disc = disc;
        Year = year;
        DirectoryPath = directoryPath;
    }

    public Podcast(AlbumId albumId, string name)
    {
        Id = albumId;
        Name = name;
    }

    // Required for EF core
#pragma warning disable CS8618
    private Podcast()
    {
    }
#pragma warning restore CS8618
    
    public override Guid CollectionId => (Guid)Id;
    
    public AlbumId Id { get; init; }
    public override string Name { get; set; }
    public override string Artist { get; set; } = string.Empty;
    
    public uint Year { get; set; }
    
    public uint Disc { get; set; }
    
    public List<Track> Tracks { get; init; } = [];

    public string DirectoryPath { get; set; } = string.Empty;
    
    public override string? ArtworkPath { get; set; }

    public override List<Track> OrderedTracks
    {
        get
        {
            return Tracks
                .OrderBy(x => x.Index)
                .ToList();
        }
    }
    
    public string GenerateArtworkPath()
    {
        return FileTypes.CreateArtworkFilename(DirectoryPath);
    }
}
