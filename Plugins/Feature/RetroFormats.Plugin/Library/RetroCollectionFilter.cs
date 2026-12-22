// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Extensibility;
using RetroFormats.Plugin.Badges;
using RetroFormats.Plugin.Data.Models;

namespace RetroFormats.Plugin.Library;

// Narrows a loaded collection to the subsongs whose machine/format badges satisfy the active grid filter, so
// opening a filtered tile shows only the matching subsongs — the same narrowing the loader already applies for
// min-subsong-duration, done here because the badge selection is UI state. Both the displayed rows and the
// collection handed to playback are built from the result, so their indices stay consistent.
internal static class RetroCollectionFilter
{
    // Returns the collection unchanged (no copy) when the filter has nothing to say about it — either no chip
    // is selected, or the collection is not one the filter admits. That second case is the collection opened
    // from outside the filtered grid: a global-search hit, a remote or queue open. The grid's chips narrow the
    // tiles they show; a collection they exclude never appears among them, so they have no say over its
    // subsongs and it opens in full rather than as an empty list. Otherwise a shallow copy carrying only the
    // matching subsongs.
    public static RetroCollection Apply(RetroCollection source, BadgeFilter filter)
    {
        if (filter.IsEmpty || !filter.Matches(CollectionBadges(source)))
        {
            return source;
        }

        return source.WithTracks(
            source.Tracks.Where(track => filter.Matches(RetroTrackBadges.For(track))).ToList());
    }

    // The badges the collection as a whole carries — the union of its subsongs' — which is exactly the badge
    // set the grid builds its tile from (RetroCollectionBadges over the summary's distinct machines and
    // formats), so "the filter admits this collection" means the same here as it does for the tile.
    private static IEnumerable<MediaBadge> CollectionBadges(RetroCollection source)
        => source.Tracks.SelectMany(RetroTrackBadges.For);
}