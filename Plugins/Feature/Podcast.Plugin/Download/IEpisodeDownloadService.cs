// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.TypedIds;
using Podcast.Plugin.Files;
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

    // Moves a feed's existing downloads from its current pool into newPoolId, re-points the
    // episodes' local paths, and persists the new pool. Returns false on copy failure.
    Task<bool> MoveFeedToPoolAsync(
        Guid feedId,
        MediaPoolId newPoolId,
        IProgress<FileCopyProgress>? progress = null,
        CancellationToken cancellationToken = default);
}