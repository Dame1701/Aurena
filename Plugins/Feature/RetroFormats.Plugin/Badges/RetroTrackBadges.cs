// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Extensibility;
using RetroFormats.Plugin.Data.Models;

namespace RetroFormats.Plugin.Badges;

// The filterable badges a single subsong carries: its chiptune format (or BEEPER) and, when the machine is
// known, its source platform. The one place a subsong's badges are minted, so the badge a row shows and the
// key the detail-list filter matches on are built identically — a filter key can never drift between them.
// Mirrors RetroCollectionBadges, which does the same for a whole-collection summary.
internal static class RetroTrackBadges
{
    public static IEnumerable<MediaBadge> For(RetroTrack track)
    {
        yield return Format(track);
        if (RetroBadges.Platform(track.Platform) is { } platform)
        {
            yield return platform;
        }
    }

    // A pure beeper tune reads "BEEPER"; every other subsong takes the badge for its file extension.
    public static MediaBadge Format(RetroTrack track)
        => track.IsBeeper
            ? RetroBadges.Beeper
            : RetroBadges.FromExtension(Path.GetExtension(track.FilePath).TrimStart('.'));
}