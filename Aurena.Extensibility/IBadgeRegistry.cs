// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Extensibility;

// The one central store of MediaBadges, aggregated from every IBadgeCatalogContributor at startup. Producers
// (a track row, a search provider) resolve badges through it so a given file type reads identically wherever
// it appears; a future filter reads All / InCategory to build its facets. Provided by the host, consumed by
// plugins and the UI.
public interface IBadgeRegistry
{
    // Every registered badge, across all plugins — the source a badge filter enumerates.
    IReadOnlyList<MediaBadge> All { get; }

    // The registered badges in one facet (e.g. every FileFormat), for a filter that groups by category.
    IReadOnlyList<MediaBadge> InCategory(BadgeCategory category);

    // Resolves a badge by its stable Key. False when no plugin registered it.
    bool TryGet(string key, out MediaBadge badge);

    // The FileFormat badge for a file, keyed by its extension (a full path or a bare extension, with or
    // without the leading dot). Returns the registered badge when a plugin declared that extension; otherwise
    // a fallback badge labelled with the upper-cased extension, so an unknown format still reads sensibly.
    MediaBadge ForFileExtension(string filePathOrExtension);
}