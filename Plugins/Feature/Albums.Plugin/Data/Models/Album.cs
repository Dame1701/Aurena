// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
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

    // The header the editor saved, shown on the live album at once rather than after the next load.
    internal void Retitle(string name, string artist, uint year)
    {
        Name = name;
        Artist = artist;
        Year = year;
    }

    // Takes the descriptive fields another writer committed (a save, a rescan, a MusicBrainz scan filling in
    // genres) from the snapshot published for them, in place. The live album stays the one the track rows and
    // any in-flight playback hold, so it is updated rather than replaced. The version moves too, so the next
    // save checks against the latest row — essential after a conflict reload, or the editor would conflict
    // forever.
    internal void AdoptFrom(AlbumSnapshot snapshot)
    {
        Name = snapshot.Name;
        Artist = snapshot.Artist;
        Year = snapshot.Year;
        Version = snapshot.Version;
        Genres = [..snapshot.Genres];
    }

    internal bool GenresDifferFrom(AlbumSnapshot snapshot)
        => !Genres.SequenceEqual(snapshot.Genres, StringComparer.OrdinalIgnoreCase);

    // Whether the snapshot puts the album's folder or any of its track files somewhere else. A metadata-only
    // update carries identical paths and moves nothing.
    internal bool IsRelocatedBy(AlbumSnapshot snapshot)
        => DirectoryPath != snapshot.DirectoryPath
           || snapshot.OrderedTracks.OfType<IFileTrack>().Any(file =>
               Tracks.FirstOrDefault(t => t.Id == file.Id) is { } live
               && (live.FilePath != file.FilePath || live.MediaPoolId != file.MediaPoolId));

    // Mirrors a relocation's committed on-disk locations from a fresh snapshot, in place. A rename moves the
    // album's folder and every track file to a new folder (and deletes the old one), so an open track list
    // still holding the pre-move album would otherwise resolve its tracks — and its own folder, for a
    // subsequent move — to paths that no longer exist. Matching by TrackId and mutating the existing tracks
    // (rather than swapping in the snapshot) keeps the live collection, its track view models and any
    // in-flight playback intact; only the relative paths, invalidated by the move, change.
    internal void AdoptLocationsFrom(AlbumSnapshot snapshot)
    {
        DirectoryPath = snapshot.DirectoryPath;

        var liveById = Tracks.ToDictionary(t => t.Id);
        foreach (var file in snapshot.OrderedTracks.OfType<IFileTrack>())
        {
            if (liveById.TryGetValue(file.Id, out var live))
            {
                live.FilePath = file.FilePath;
                live.MediaPoolId = file.MediaPoolId;
            }
        }
    }
}
