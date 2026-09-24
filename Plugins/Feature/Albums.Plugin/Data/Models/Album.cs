// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.ComponentModel.DataAnnotations.Schema;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;

namespace Albums.Plugin.Data.Models;

internal sealed class Album : TrackCollection, IGenredCollection, IReleasedCollection, IArtworkCollection
{
    private string? _assignedArtist;

    public Album(string name, string artist, uint year)
    {
        Id = AlbumId.Generate();
        Name = name;
        Artist = artist;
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

    // Optimistic-concurrency token. Travels with the album the editor loads, so a save can tell whether
    // another writer (a rescan, a future remote edit) changed the row since the edit session began.
    // Bumped by AlbumRepository.AddOrUpdateAsync only when the album graph actually changed (not on a
    // no-op re-scan); configured as the concurrency token in AlbumEntityConfiguration. Empty on rows
    // created before the token existed — they match on Empty
    // until their first save stamps a real value (graceful, no spurious conflicts).
    public Guid Version { get; set; }

    public ArtistId ArtistId { get; set; }

    public Artist? ArtistRef { get; set; }

    public string? MbReleaseGroupId { get; set; }

    public List<string> Genres { get; set; } = [];

    public DateTime DateAdded { get; set; }

    public List<AlbumTrack> Tracks { get; init; } = [];

    public string DirectoryPath { get; set; } = string.Empty;

    public MediaPoolId MediaPoolId { get; set; }

    [NotMapped] public MediaPool? MediaPool { get; set; }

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

    [NotMapped]
    public string? ArtworkPath
    {
        get => MediaPool is not null ? FileTypes.GetArtworkStorePath(MediaPool.RootPath, Id) : null;
        set { }
    }

    IReadOnlyList<string> IGenredCollection.Genres => Genres;

    // The album artist as a name. The persisted truth is the Alb_Artist row behind ArtistId/ArtistRef, so
    // the getter reads through to it — a loaded album carries its artist without every read path having to
    // remember to copy the name across (it used to, in two identical helpers over fifteen call sites, and a
    // forgotten copy resolved the next save to the empty artist). The setter records *intent*: the editor
    // and the scanners assign a name before its row exists, so an assigned name wins until
    // AlbumRepository.AddOrUpdateAsync resolves it to a row — which it does from this very value, so the
    // two cannot then disagree. Deliberately not an EF backing field: the column is ArtistId, not a name.
    [NotMapped]
    public string Artist
    {
        get => _assignedArtist ?? ArtistRef?.Name ?? string.Empty;
        set => _assignedArtist = value;
    }

    public uint Year { get; set; }
}