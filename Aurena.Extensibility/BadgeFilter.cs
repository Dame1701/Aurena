// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;

namespace Aurena.Extensibility;

// An immutable selection of badges to narrow a track list by. Standard facet semantics: OR within a category
// (any selected format matches) and AND across categories (a selected format AND a selected platform must
// both be present). Empty means no narrowing. The selection carries whole MediaBadges, not bare keys, so the
// filter knows each key's category without a lookup — the host and the album/retro track lists all narrow
// through the same Matches, so a filter behaves identically wherever it is applied.
public sealed record BadgeFilter
{
    public static readonly BadgeFilter Empty = new()
    {
        Selected = ImmutableArray<MediaBadge>.Empty
    };

    // The chosen badges. Empty ⇒ Matches is always true.
    public required ImmutableArray<MediaBadge> Selected { get; init; }

    public bool IsEmpty => Selected.IsDefaultOrEmpty;

    // True when the given badges satisfy the filter: for every category the user selected in, at least one of
    // its selected keys is present (OR within a category); every selected category must be satisfied (AND
    // across categories). A track with no badge in a selected category therefore fails — an album track (no
    // platform) is excluded the moment a platform is selected, which is what "tracks only, this platform"
    // means.
    public bool Matches(IEnumerable<MediaBadge> badges)
    {
        if (IsEmpty)
        {
            return true;
        }

        var present = badges.Select(badge => badge.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Selected
            .GroupBy(badge => badge.Category)
            .All(category => category.Any(badge => present.Contains(badge.Key)));
    }

    // Convenience for a producer that carries individual, possibly-null badges (a format plus an optional
    // platform): nulls are ignored before matching.
    public bool Matches(params MediaBadge?[] badges)
        => Matches(badges.Where(badge => badge is not null).Select(badge => badge!));
}