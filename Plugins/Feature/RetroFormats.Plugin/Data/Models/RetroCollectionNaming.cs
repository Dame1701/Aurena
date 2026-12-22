// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace RetroFormats.Plugin.Data.Models;

// Auto-derived collection names come from the directory name, where HVSC-style underscores stand in
// for spaces — so the displayed name cleans them up (mirrors RetroTrack.DisplayFileName). A user-set
// CustomName is real text the user typed, so it wins untouched.
internal static class RetroCollectionNaming
{
    public static string DisplayName(string? customName, string autoName) =>
        customName ?? CleanAutoName(autoName);

    // Retro has no artist entity, so a collection's "artist" is its explicit CustomArtist, falling back to
    // the collection's display name (a SID pack is effectively self-titled). Shared by the library/browse
    // path and the playing collection so both surface the same name.
    public static string ArtistName(string? customArtist, string? customName, string autoName) =>
        string.IsNullOrWhiteSpace(customArtist) ? DisplayName(customName, autoName) : customArtist;

    // The auto-derived directory name with HVSC-style underscores shown as spaces. Used both for
    // display and for the search index, so a folder named "Maniac_Mansion" matches "maniac mansion".
    public static string CleanAutoName(string autoName) => autoName.Replace('_', ' ');
}