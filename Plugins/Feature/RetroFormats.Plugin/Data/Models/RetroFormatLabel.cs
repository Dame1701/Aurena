// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace RetroFormats.Plugin.Data.Models;

// The one rule that turns a track's file into its chiptune format label ("SID", "AY", "BEEPER") — the
// value a badge is minted from. Shared by the search snapshot, the grid summary's format facets and the
// repository's summary pre-pass, so the label a track shows can never drift from the one a filter narrows
// by. A pure Spectrum beeper tune is a .ay that never drives the AY chip, so it reads "BEEPER" rather than
// the misleading "AY"; every other file is its extension upper-cased.
internal static class RetroFormatLabel
{
    public static string For(bool isBeeper, string filePath)
        => isBeeper
            ? "BEEPER"
            : Path.GetExtension(filePath).TrimStart('.').ToUpperInvariant();
}