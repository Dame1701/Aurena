// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.ComponentModel.DataAnnotations.Schema;
using Aurena.Core.Abstractions;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;

namespace Playlists.Plugin.Data.Models;

public sealed class Playlist : TrackCollection, IArtworkCollection
{
    public Playlist(string name)
    {
        Id = PlaylistId.Generate();
        Name = name;
    }

    // Required for EF core
#pragma warning disable CS8618
    private Playlist()
    {
    }
#pragma warning restore CS8618

    [NotMapped] public override Guid CollectionId => (Guid)Id;

    public PlaylistId Id { get; init; }

    // Optimistic-concurrency token. Travels with the loaded playlist (and round-trips through the
    // editor and remote serialization), so a save can tell whether another writer changed
    // the row since this copy was read. Bumped on every persist in PlaylistRepository.AddOrUpdateAsync;
    // configured as the concurrency token in PlaylistEntityConfiguration.
    public Guid Version { get; set; }

    // Non-null marks a smart playlist: its tracks are computed from these rules (a serialised
    // SmartPlaylistDefinition) rather than stored as PlaylistTracks rows. Null for ordinary manual playlists.
    // Unbounded by design — a serialised rule document, not a length-capped field.
    // ReSharper disable once EntityFramework.ModelValidation.UnlimitedStringLength
    public string? SmartRules { get; set; }

    // True for the code-defined built-in smart playlists, which are surfaced read-only and never
    // persisted. Transient; not a database column.
    [NotMapped] public bool IsBuiltIn { get; set; }

    [NotMapped] public bool IsSmart => SmartRules is not null;

    // Non-null marks an imported playlist: one built by referencing an external .m3u8 (this holds that
    // file's path), whose rows link straight to files on disk rather than to tracks in a media pool. Null
    // for library-backed playlists. Persisted, like SmartRules — the imported "type" is a flag on this one
    // class, not a subclass, matching how IsSmart/IsBuiltIn already work.
    // ReSharper disable once EntityFramework.ModelValidation.UnlimitedStringLength
    public string? ImportedFromPath { get; set; }

    [NotMapped] public bool IsImported => ImportedFromPath is not null;

    public override string Name { get; set; }

    public override List<ITrack> OrderedTracks =>
        PlaylistTracks
            .OrderBy(x => x.Index)
            .Select(ITrack (x) => x.RowTrack)
            .ToList();

    public List<PlaylistTrack> PlaylistTracks { get; init; } = [];

    public override string SourcePluginName => "Playlists";

    // Carried for future playlist cover art (IArtworkCollection); persisted, unlike artist/year which
    // playlists genuinely don't have and so are no longer on the base.
    // ReSharper disable once EntityFramework.ModelValidation.UnlimitedStringLength
    public string? ArtworkPath { get; init; }

    public void SyncTracks(List<PlaylistTrack> playlistTracks)
    {
        PlaylistTracks.Clear();
        for (var i = 0; i < playlistTracks.Count; i++)
        {
            playlistTracks[i].Index = i;
        }

        PlaylistTracks.AddRange(playlistTracks);
    }
}