// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Podcast.Plugin.Data.Models;

namespace Podcast.Plugin.Feeds;

internal interface IPodcastFeedReader
{
    Task<PodcastFeed?> ReadAsync(string feedUrl, CancellationToken cancellationToken = default);
}