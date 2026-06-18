// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Podcast.Plugin.Data.Models;

namespace Podcast.Plugin.Feeds;

internal interface IPodcastFeedReader
{
    Task<PodcastFeed?> ReadAsync(string feedUrl, CancellationToken cancellationToken = default);
}