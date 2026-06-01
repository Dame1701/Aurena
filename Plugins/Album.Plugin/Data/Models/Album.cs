// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.ComponentModel.DataAnnotations.Schema;
using Audora.Core;
using Audora.Core.Abstractions;
using Audora.Core.Models;
using Audora.Core.TypedIds;
using MessagePack;

namespace Album.Plugin.Data.Models;

[MessagePackObject(true)]
public sealed class Album : TrackCollection
{
    // Artist is stored as a FK to Alb_Artist; this backing field holds the name
    // in memory for display and event payloads.
    private string _artist = string.Empty;

    public Album(string name, string artist, uint disc, uint year)
    {
        Id = AlbumId.Generate();
        Name = name;
        _artist = artist;
        Disc = disc;
        Year = year;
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

    public string SortName { get; set; } = string.Empty;

    [NotMapped]
    public override string Artist
    {
        get => _artist;
        set => _artist = value ?? string.Empty;
    }

    public ArtistId ArtistId { get; set; }

    [IgnoreMember] public Artist? ArtistRef { get; set; }

    public override uint Year { get; set; }

    public uint Disc { get; set; }

    public string? MbReleaseGroupId { get; set; }

    public List<string> Genres { get; set; } = [];

    public DateTime DateAdded { get; set; }

    public List<AlbumTrack> Tracks { get; init; } = [];

    [NotMapped]
    public string DirectoryPath =>
        Tracks.FirstOrDefault()?.FilePath is string fp ? Path.GetDirectoryName(fp) ?? string.Empty : string.Empty;

    [NotMapped] public MediaPoolId? MediaPoolId => Tracks.FirstOrDefault()?.MediaPoolId;

    [NotMapped] public MediaPool? MediaPool { get; set; }

    [NotMapped]
    public override string? ArtworkPath
    {
        get => MediaPool is not null ? FileTypes.GetArtworkStorePath(MediaPool.RootPath, Id) : null;
        set { }
    }

    public override List<ITrack> OrderedTracks
    {
        get
        {
            return Tracks
                .OrderBy(x => x.DiscNumber)
                .ThenBy(x => x.Index)
                .Cast<ITrack>()
                .ToList();
        }
    }

    public override bool IsEditable => true;

    public override string SourcePluginName => "Albums";
}