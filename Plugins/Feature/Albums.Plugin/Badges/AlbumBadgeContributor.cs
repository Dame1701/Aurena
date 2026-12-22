// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Engine;
using Aurena.Extensibility;

namespace Albums.Plugin.Badges;

// Declares the badges the Albums plugin can emit: one FileFormat badge per supported audio extension (drawn
// from the same set the engine scans, so the catalogue never drifts from what actually imports) plus the
// "Album" collection Kind badge shown on an album-level search row. The host aggregates this into the
// IBadgeRegistry; the plugin's absence simply drops these from the vocabulary.
internal sealed class AlbumBadgeContributor : IBadgeCatalogContributor
{
    public IReadOnlyList<MediaBadge> KnownBadges { get; } =
    [
        .. AlbumEngineContributor.SupportedExtensions.Select(AlbumBadges.FromExtension),
        AlbumBadges.AlbumKind
    ];
}