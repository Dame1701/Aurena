// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Extensibility;

namespace Podcast.Plugin.Badges;

// The one place the Podcast plugin mints its MediaBadges, so a search result's badge and the catalogue's
// registered badges are built the same way — a filter key can never drift between them.
internal static class PodcastBadges
{
    // The collection-kind badge for a feed-level hit — a show has no single file format.
    internal static readonly MediaBadge PodcastKind =
        new()
        {
            Key = "podcast",
            Label = "Podcast",
            Category = BadgeCategory.Kind
        };

    // The audio formats a downloaded episode can carry — the file-format facet the catalogue registers.
    internal static readonly IReadOnlyList<string> EpisodeFormats = ["mp3", "m4a", "aac", "ogg", "opus"];

    // The file-format badge from an episode's already-computed format label (e.g. "MP3").
    internal static MediaBadge Format(string formatLabel)
        => new()
        {
            Key = formatLabel.ToLowerInvariant(),
            Label = formatLabel.ToUpperInvariant(),
            Category = BadgeCategory.FileFormat
        };
}