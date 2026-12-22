// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Albums.Plugin.Tracks;

// How the track number and disc number edit fields read: the one rule for a typed-in value, and how a stored
// number appears in its field. The save snapshot, the in-memory mirror, the live sidecar proposal and the
// session's baseline all go through it, so they cannot disagree.
internal static class TrackEditFields
{
    // A whole number from 1 up, otherwise the field is ignored and the value already held stands.
    internal static int ParseNumber(string? edited, int current)
        => TryParseNumber(edited, out var number) ? number : current;

    internal static bool TryParseNumber(string? edited, out int number)
        => int.TryParse(edited, out number) && number >= 1;

    // The baseline must be built from the same projection as TrackViewModel.ResetEditFields, or a track
    // numbered outside 1..99 (an unindexed 0) opens already dirty.
    internal static string AsEditField(int number) => Math.Clamp(number, 1, 99).ToString();
}
