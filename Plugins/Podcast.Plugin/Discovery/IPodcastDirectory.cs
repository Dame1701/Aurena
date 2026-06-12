// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Podcast.Plugin.Discovery;

internal interface IPodcastDirectory
{
    string Name { get; }

    int Priority { get; }

    bool IsConfigured { get; }

    Task<IReadOnlyList<PodcastSearchResult>> SearchAsync(string term, CancellationToken cancellationToken = default);
}