// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.MediaLibrary;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Podcast.Plugin.Data.Models;
using Podcast.Plugin.Data.Repository;
using Podcast.Plugin.Shared;

namespace Podcast.Plugin.Download;

internal sealed class EpisodeDownloadService(IHttpClientFactory httpClientFactory,
    IServiceScopeFactory scopeFactory,
    IMediaPoolService mediaPoolService,
    IFileRemover fileRemover,
    ILogger<EpisodeDownloadService> logger)
    : IEpisodeDownloadService
{

    public async Task<string?> DownloadAsync(
        PodcastEpisode episode,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (episode.LocalPath is { Length: > 0 } existing && File.Exists(existing))
        {
            return existing;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IPodcastRepository>();

        var poolId = await repository.GetFeedPoolAsync(episode.FeedId, cancellationToken);
        var directory = GetDownloadDirectory(episode.FeedId, poolId);
        if (directory is null)
        {
            logger.LogWarning(
                "[Podcast] Cannot download {Episode}: feed {FeedId} has no resolvable media pool",
                episode.Name, episode.FeedId);
            return null;
        }

        Directory.CreateDirectory(directory);

        // Keep the library scan out of the podcast download area, so episodes never turn into GUID-named
        // "albums". The marker is an ordinary file in the feed folder, so it travels with the episodes when
        // a feed is relocated to another pool. Mechanism lives in the engine (MediaScanExclusion); this is
        // the podcast plugin choosing to apply it to its own folder.
        MediaScanExclusion.EnsureMarker(directory);

        var path = Path.Combine(directory, BuildFileName(episode));

        try
        {
            var client = httpClientFactory.CreateClient(PodcastHttpClient.Name);
            using var response = await client.GetAsync(
                episode.EnclosureUrl,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);
            response.EnsureSuccessStatusCode();

            var total = response.Content.Headers.ContentLength;
            await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken))
            await using (var target = File.Create(path))
            {
                var buffer = new byte[81920];
                long received = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    received += read;
                    if (total is > 0)
                    {
                        progress?.Report(Math.Clamp((double)received / total.Value, 0, 1));
                    }
                }
            }

            await repository.SetEpisodeLocalPathAsync(episode.Id, path, cancellationToken);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork<PodcastContext>>()
                .SaveChangesAsync(cancellationToken);

            episode.LocalPath = path;
            return path;
        }
        catch (OperationCanceledException)
        {
            TryDeletePartial(path);
            throw;
        }
        catch (Exception ex)
        {
            TryDeletePartial(path);
            logger.LogWarning(ex, "[Podcast] Download failed for {Episode}", episode.Name);
            return null;
        }
    }

    public async Task DeleteDownloadsAsync(Guid feedId, MediaPoolId? poolId)
    {
        var directory = GetDownloadDirectory(feedId, poolId);
        if (directory is null)
        {
            return;
        }

        try
        {
            // Honours the user's "move deleted files to the Trash" preference; permanent delete when off.
            // RemoveAsync is a no-op when the directory is absent.
            await fileRemover.RemoveAsync(directory);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "[Podcast] Failed to delete downloads for feed {FeedId}", feedId);
        }
    }

    public string? GetDownloadDirectory(Guid feedId, MediaPoolId? poolId)
    {
        if (poolId is not { } id || mediaPoolService.GetById(id) is not { } pool)
        {
            return null;
        }

        return Path.Combine(pool.RootPath, PodcastPaths.FeedDirRelative(feedId));
    }

    private void TryDeletePartial(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "[Podcast] Failed to delete partial download {Path}", path);
        }
    }

    private static string BuildFileName(PodcastEpisode episode)
    {
        var extension = Path.GetExtension(new Uri(episode.EnclosureUrl).AbsolutePath);
        if (string.IsNullOrWhiteSpace(extension) || extension.Length > 5)
        {
            extension = ".mp3";
        }

        var safe = string.Concat(episode.EpisodeGuid.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        if (safe.Length > 100)
        {
            safe = safe[..100];
        }

        return safe + extension;
    }
}