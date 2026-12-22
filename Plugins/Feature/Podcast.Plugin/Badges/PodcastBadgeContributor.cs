// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Extensibility;

namespace Podcast.Plugin.Badges;

// Declares the badges the Podcast plugin can emit: a FileFormat badge per episode audio format plus the
// "Podcast" collection Kind badge shown on a feed-level search row. The host aggregates this into the
// IBadgeRegistry; the plugin's absence simply drops these from the vocabulary.
internal sealed class PodcastBadgeContributor : IBadgeCatalogContributor
{
    public IReadOnlyList<MediaBadge> KnownBadges { get; } =
    [
        .. PodcastBadges.EpisodeFormats.Select(PodcastBadges.Format),
        PodcastBadges.PodcastKind
    ];
}