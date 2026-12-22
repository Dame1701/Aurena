// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using RetroFormats.Plugin.Data.Models;

namespace RetroFormats.Plugin.Library;

// The single canonical order for a retro collection's subsongs: subsongs of one file kept together,
// files alphabetical (by name without extension), subsongs within a file by their index. Shared by
// RetroTrackCollection.OrderedTracks (playback + Remote Web + jukebox/Subsonic) and the in-app track
// list (display + group headers) so every surface shows the same sequence.
internal static class RetroTrackOrdering
{
    public static List<RetroTrack> Ordered(IEnumerable<RetroTrack> tracks) =>
        tracks
            .GroupBy(t => Path.GetFileNameWithoutExtension(t.FilePath))
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .SelectMany(g => g.OrderBy(t => t.SubsongIndex))
            .ToList();
}