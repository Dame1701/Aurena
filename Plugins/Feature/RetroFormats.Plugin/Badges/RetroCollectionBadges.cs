// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Extensibility;
using RetroFormats.Plugin.Data.Models;

namespace RetroFormats.Plugin.Badges;

// The badges a grid collection can be filtered by: one per machine it spans and one per chiptune format it
// contains, minted through RetroBadges so a collection facet reads identically to the same badge on a track
// row or a search hit. Kind is deliberately absent — the grid narrows collections, and every retro
// collection is the same kind.
internal static class RetroCollectionBadges
{
    public static IEnumerable<MediaBadge> For(RetroCollectionSummary summary)
    {
        foreach (var platform in summary.Platforms)
        {
            if (RetroBadges.Platform(platform) is { } platformBadge)
            {
                yield return platformBadge;
            }
        }

        foreach (var format in summary.Formats)
        {
            yield return RetroBadges.Format(format);
        }
    }
}