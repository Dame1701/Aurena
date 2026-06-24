// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Podcast.Plugin.Artwork;

internal interface IPodcastArtworkCache
{
    Task<string?> GetLocalPathAsync(string? imageUrl, CancellationToken cancellationToken = default);
}