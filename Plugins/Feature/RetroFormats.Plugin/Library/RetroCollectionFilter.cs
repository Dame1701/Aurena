// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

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
    // An empty filter returns the collection unchanged (no copy on the common no-filter path); otherwise a
    // shallow copy carrying only the matching subsongs.
    public static RetroCollection Apply(RetroCollection source, BadgeFilter filter)
        => filter.IsEmpty
            ? source
            : source.WithTracks(
                source.Tracks.Where(track => filter.Matches(RetroTrackBadges.For(track))).ToList());
}
