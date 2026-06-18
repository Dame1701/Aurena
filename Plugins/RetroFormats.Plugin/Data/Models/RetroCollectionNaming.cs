// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace RetroFormats.Plugin.Data.Models;

// Auto-derived collection names come from the directory name, where HVSC-style underscores stand in
// for spaces — so the displayed name cleans them up (mirrors RetroTrack.DisplayFileName). A user-set
// CustomName is real text the user typed, so it wins untouched.
internal static class RetroCollectionNaming
{
    public static string DisplayName(string? customName, string autoName) =>
        customName ?? CleanAutoName(autoName);

    // The auto-derived directory name with HVSC-style underscores shown as spaces. Used both for
    // display and for the search index, so a folder named "Maniac_Mansion" matches "maniac mansion".
    public static string CleanAutoName(string autoName) => autoName.Replace('_', ' ');
}
