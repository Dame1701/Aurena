// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Extensibility;

// A single short, capitalised label shown as a pill and — in time — a unit a search filters on. Deeply
// immutable (three value-type members), so it rides a GlobalSearchResult, or any bus event, freely. Plugins
// register the badges they can emit through IBadgeCatalogContributor, and every producer resolves the same
// MediaBadge through IBadgeRegistry, so a given file type reads identically wherever it appears.
public sealed record MediaBadge
{
    // The stable filter key — lower-case, never localised. Two badges are the same badge iff their Keys
    // match, so a persisted filter selection keeps meaning across launches (e.g. "flac", "sid", "spectrum").
    public required string Key { get; init; }

    // What the pill shows (e.g. "FLAC") — short and capitalised, usually the Key upper-cased.
    public required string Label { get; init; }

    // The facet this badge groups under, used for its colour and for grouping in a filter.
    public required BadgeCategory Category { get; init; }
}