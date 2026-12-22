// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core.TypedIds;

namespace Playlists.Plugin.Data.Models;

// Immutable command payload a view publishes to create or persist a playlist, so no live Playlist entity
// crosses the bus. PlaylistMediaLibrary's lane hydrates a detached Playlist from it (ToPlaylist) and feeds
// the repository, which treats its input as a read-only value source. Version rides along so an edit built
// from a snapshot round-trips the optimistic-concurrency token; it is ignored on an insert (the repository
// stamps a fresh one).
internal sealed record PlaylistWrite(
    PlaylistId Id,
    string Name,
    Guid Version,
    string? SmartRules,
    ImmutableArray<PlaylistTrackSnapshot> Tracks,
    // The source .m3u8's path for an imported playlist; null for every other kind. Defaulted so the existing
    // create/save call sites are unaffected.
    string? ImportedFromPath = null)
{
    public Playlist ToPlaylist() => new(Name)
    {
        Id = Id,
        Version = Version,
        SmartRules = SmartRules,
        ImportedFromPath = ImportedFromPath,
        PlaylistTracks = [.. Tracks.Select(t => t.ToPlaylistTrack())]
    };
}