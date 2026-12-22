// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.MediaLibrary;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Podcast.Plugin.Data.Repository;

namespace Podcast.Plugin.Download;

// One-shot startup task: drops the scan-exclusion marker into the download folder of every existing
// subscription. New downloads mark themselves (EpisodeDownloadService), but feeds downloaded before the
// marker convention existed have unmarked folders — their episodes would keep being scanned as GUID
// "albums" until a fresh episode arrived. Marking them here lets the next library scan skip the folders,
// and the album prune clear the stale albums a past scan created. Idempotent, so running every launch is
// harmless.
internal sealed class PodcastScanExclusionBackfill(
    IServiceScopeFactory scopeFactory,
    IEpisodeDownloadService downloadService,
    ILogger<PodcastScanExclusionBackfill> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var repository = scope.ServiceProvider.GetRequiredService<IPodcastRepository>();

            foreach (var feed in await repository.GetSubscriptionsAsync(cancellationToken))
            {
                var directory = downloadService.GetDownloadDirectory(feed.CollectionId, feed.DownloadPoolId);
                if (directory is not null && Directory.Exists(directory))
                {
                    MediaScanExclusion.EnsureMarker(directory);
                }
            }
        }
        catch (Exception ex)
        {
            // Best-effort: a failure here must never block app startup. Worst case the folders stay
            // scannable until their next download marks them.
            logger.LogWarning(ex, "[Podcast] Failed to backfill scan-exclusion markers for existing downloads");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}