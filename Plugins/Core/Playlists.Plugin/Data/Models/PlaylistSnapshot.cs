// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;

namespace Playlists.Plugin.Data.Models;

// Immutable boundary snapshot of a Playlist: the frozen view the detail view-model and the
// open-collection seam consume, so the live mutable Playlist never escapes PlaylistMediaLibrary's
// lane. Extends the play-boundary TrackCollectionSnapshot with the playlist-management facts the
// grid/editor/detail read (IsSmart / IsBuiltIn / Version / SmartRules); the base freezes name,
// ordered tracks and the capability interfaces. Travels as its TrackCollectionSnapshot base on
// OpenCollectionEvent — only the Playlists plugin downcasts to this, so it stays internal.
internal sealed class PlaylistSnapshot : TrackCollectionSnapshot
{
    private PlaylistSnapshot(Playlist source) : base(source)
    {
        Id = source.Id;
        Version = source.Version;
        SmartRules = source.SmartRules;
        IsBuiltIn = source.IsBuiltIn;
        ImportedFromPath = source.ImportedFromPath;
        Rows = [.. source.PlaylistTracks.OrderBy(t => t.Index).Select(PlaylistTrackSnapshot.From)];
    }

    public PlaylistId Id { get; }

    // The optimistic-concurrency token, carried so an edit built from this snapshot can round-trip it
    // back on the save payload (else concurrency detection breaks).
    public Guid Version { get; }

    public string? SmartRules { get; }

    public bool IsBuiltIn { get; }

    public bool IsSmart => SmartRules is not null;

    // The source .m3u8's path for an imported playlist; null otherwise. Drives the imported pill and the
    // context-menu Delete on the grid tile / detail header.
    public string? ImportedFromPath { get; }

    public bool IsImported => ImportedFromPath is not null;

    // The playlist's rows as immutable values, ordered by Index. Carries the row identity the base
    // OrderedTracks projection drops, so the editor can rebuild a save that preserves each row.
    public ImmutableArray<PlaylistTrackSnapshot> Rows { get; }

    public static PlaylistSnapshot From(Playlist source) => new(source);

    // Builds the immutable save command for an edit of this playlist. Callers pass the changed name and/or
    // the reordered rows; anything omitted is carried over unchanged. Version rides along so the save
    // round-trips the optimistic-concurrency token.
    public PlaylistWrite ToWrite(string? name = null, ImmutableArray<PlaylistTrackSnapshot>? tracks = null)
        => new(Id, name ?? Name, Version, SmartRules, tracks ?? Rows, ImportedFromPath);

    // Rehydrates a detached Playlist (e.g. so a smart playlist's query can be re-run off the lane on a
    // private instance). Never shared — the mutable entity does not escape.
    public Playlist ToPlaylist() => new(Name)
    {
        Id = Id,
        Version = Version,
        SmartRules = SmartRules,
        ImportedFromPath = ImportedFromPath,
        PlaylistTracks = [.. Rows.Select(r => r.ToPlaylistTrack())]
    };
}