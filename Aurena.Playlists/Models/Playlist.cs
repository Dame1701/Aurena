// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.ComponentModel.DataAnnotations.Schema;
using Aurena.Core.Abstractions;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using MessagePack;

namespace Aurena.Playlists.Models;

[MessagePackObject(true)]
public sealed class Playlist : TrackCollection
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
    // editor and MessagePack/remote serialization), so a save can tell whether another writer changed
    // the row since this copy was read. Bumped on every persist in PlaylistRepository.AddOrUpdateAsync;
    // configured as the concurrency token in PlaylistEntityConfiguration.
    public Guid Version { get; set; }

    // Non-null marks a smart playlist: its tracks are computed from this serialised SmartPlaylistDefinition
    // rather than stored as PlaylistTracks rows. Null for ordinary manual playlists.
    public string? DefinitionJson { get; set; }

    // True for the code-defined built-in smart playlists, which are surfaced read-only and never
    // persisted. Transient; not a database column.
    [NotMapped] [IgnoreMember] public bool IsBuiltIn { get; set; }

    [NotMapped] [IgnoreMember] public bool IsSmart => DefinitionJson is not null;

    public override string Name { get; set; }

    // Artist and Year (from TrackCollection) don't apply to playlists — not overridden here and not
    // persisted (ignored in PlaylistEntityConfiguration). They remain inherited only to satisfy the
    // polymorphic collection contract the host media browser and remote serialization rely on.

    public override List<ITrack> OrderedTracks
    {
        get
        {
            return PlaylistTracks
                .OrderBy(x => x.Index)
                .Select(x => x.ResolvedTrack ?? new UnresolvedTrack(x.TrackId))
                .ToList();
        }
    }

    public List<PlaylistTrack> PlaylistTracks { get; init; } = [];

    public override string SourcePluginName => "Playlists";

    public override string? ArtworkPath { get; set; }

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