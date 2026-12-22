// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Podcast.Plugin.Discovery;

internal sealed record PodcastSearchResult(
    string Title,
    string Author,
    string FeedUrl,
    string? ImageUrl,
    string ProviderId);