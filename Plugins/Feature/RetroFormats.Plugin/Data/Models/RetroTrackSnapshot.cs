// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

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

    // The chiptune format shown as the track's badge — its file extension upper-cased (e.g. "SID", "AY").
    // A pure Spectrum beeper tune is a .ay that doesn't drive the AY chip, so it badges "BEEPER" instead.
    // DisplayFileName drops the extension, so the format is taken from the raw FilePath here.
    private static string FormatOf(RetroTrack track)
        => track.IsBeeper
            ? "BEEPER"
            : Path.GetExtension(track.FilePath).TrimStart('.').ToUpperInvariant();
}
