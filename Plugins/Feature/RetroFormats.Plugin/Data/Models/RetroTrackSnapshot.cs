// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Platforms;
using Aurena.Core.TypedIds;

namespace RetroFormats.Plugin.Data.Models;

// Immutable freeze of the few RetroTrack facts a search result shows — the Retro analog of
// AlbumSnapshot. A search result crosses onto the bus (RetroTrackSearchResultsEvent), so it must
// never carry the live, mutable RetroTrack entity; the open path re-hydrates the real collection by
// id and focuses by Id, so nothing downstream needs the live track. DisplayFileName is computed once
// here (from the entity's own rule) so the value, not the derivation, travels.
internal sealed record RetroTrackSnapshot(
    TrackId Id,
    string? CustomName,
    string DisplayFileName,
    string Format,
    ComputerPlatform Platform,
    int SubsongIndex,
    TimeSpan Duration)
{
    public static RetroTrackSnapshot From(RetroTrack track) => new(
        track.Id,
        track.CustomName,
        track.DisplayFileName,
        FormatOf(track),
        track.Platform,
        track.SubsongIndex,
        track.Duration);

    // The chiptune format shown as the track's badge — the one shared rule, so a search hit's format label
    // always matches the grid's format facet and the row badge (see RetroFormatLabel).
    private static string FormatOf(RetroTrack track)
        => RetroFormatLabel.For(track.IsBeeper, track.FilePath);
}