// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;
using Podcast.Plugin.Data.Models;

namespace Podcast.Plugin.Download;

internal interface IEpisodeDownloadService
{
    Task<string?> DownloadAsync(
        PodcastEpisode episode,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default);

    Task DeleteDownloadsAsync(Guid feedId, MediaPoolId? poolId);

    // Resolves the on-disk directory a feed's episodes download into, or null when the feed
    // has no (or an unresolvable) pool. Does not create the directory.
    string? GetDownloadDirectory(Guid feedId, MediaPoolId? poolId);
}