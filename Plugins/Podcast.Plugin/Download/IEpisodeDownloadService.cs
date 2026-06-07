// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Podcast.Plugin.Models;

namespace Podcast.Plugin.Download;

public interface IEpisodeDownloadService
{
    Task<string?> DownloadAsync(
        PodcastEpisode episode,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default);

    void DeleteDownloads(Guid feedId);
}
