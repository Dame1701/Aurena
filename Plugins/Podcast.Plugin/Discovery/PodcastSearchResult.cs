// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Podcast.Plugin.Discovery;

internal sealed record PodcastSearchResult(
    string Title,
    string Author,
    string FeedUrl,
    string? ImageUrl,
    string ProviderId);