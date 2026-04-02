// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.ComponentModel.DataAnnotations.Schema;
using Audora.Core;
using Audora.Core.Models;
using Audora.Core.TypedIds;
using MessagePack;

namespace Album.Plugin.Models;

[MessagePackObject(true)]
public sealed class Album : TrackCollection
{
    public Album(string name, string artist, uint disc, uint year, string directoryPath)
    {
        Id = AlbumId.Generate();
        Name = name;
        Artist = artist;
        Disc = disc;
        Year = year;
        DirectoryPath = directoryPath;
    }

    public Album(AlbumId albumId, string name)
    {
        Id = albumId;
        Name = name;
    }

    // Required for EF core
#pragma warning disable CS8618
    private Album()
    {
    }
#pragma warning restore CS8618

    [NotMapped] public override Guid CollectionId => (Guid)Id;

    public AlbumId Id { get; init; }
    public override string Name { get; set; }
    public override string Artist { get; set; } = string.Empty;

    public override uint Year { get; set; }

    public uint Disc { get; set; }

    public List<Track> Tracks { get; init; } = [];

    public string DirectoryPath { get; set; } = string.Empty;

    public Guid? MediaPoolId { get; set; }

    public MediaPool? MediaPool { get; set; }
    
    public override string? ArtworkPath { get; set; }

    public override List<Track> OrderedTracks
    {
        get
        {
            return Tracks
                .OrderBy(x => x.DiscNumber)
                .ThenBy(x => x.Index)
                .ToList();
        }
    }

    public override bool IsEditable => true;

    public string GetResolvedPath()
    {
        return Path.Combine(MediaPool!.RootPath, DirectoryPath);
    }
    
    public string GenerateArtworkPath()
    {
        return FileTypes.CreateArtworkFilename(DirectoryPath);
    }
}