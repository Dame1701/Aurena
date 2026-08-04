// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.TypedIds;
using Podcast.Plugin.Data.Models;

namespace Podcast.Plugin.Download;

internal interface IEpisodeDownloadService
{
    Task<string?> DownloadAsync(
        PodcastEpisode episode,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default);

    void DeleteDownloads(Guid feedId, MediaPoolId? poolId);

    // Resolves the on-disk directory a feed's episodes download into, or null when the feed
    // has no (or an unresolvable) pool. Does not create the directory.
    string? GetDownloadDirectory(Guid feedId, MediaPoolId? poolId);
}