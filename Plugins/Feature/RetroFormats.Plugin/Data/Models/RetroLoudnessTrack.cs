// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace RetroFormats.Plugin.Data.Models;

// A slim projection of RetroTrack carrying only what deep-loudness grouping reads: the subsong id, its
// module's pool-relative path (which both groups a module's subsongs and derives the display name), its pool,
// its length, and its position within the module (which orders a group the way the track list draws it). The loudness enumeration selects just these columns for the pools being analysed instead of
// materialising every track entity in the library — a C64 collection is tens of thousands of subsongs, and
// loading them all (with change tracking, all columns) is what made a resume/re-scan sit for minutes before it
// could report any progress.
internal readonly record struct RetroLoudnessTrack(
    TrackId Id,
    MediaPoolId? MediaPoolId,
    string FilePath,
    TimeSpan Duration,
    int SubsongIndex)
{
    // Mirrors RetroTrack.DisplayFileName so the group label reads identically off the slim row.
    public string DisplayFileName => Path.GetFileNameWithoutExtension(FilePath).Replace('_', ' ');
}