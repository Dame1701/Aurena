// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Podcast.Plugin.Data.Models;
using Podcast.Plugin.Data.Repository;
using Podcast.Plugin.Files;
using Podcast.Plugin.Shared;

namespace Podcast.Plugin.Download;

internal sealed class EpisodeDownloadService : IEpisodeDownloadService
{
    private readonly IFileCopyService _fileCopyService;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<EpisodeDownloadService> _logger;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IServiceScopeFactory _scopeFactory;

    public EpisodeDownloadService(
        IHttpClientFactory httpClientFactory,
        IServiceScopeFactory scopeFactory,
        IMediaPoolService mediaPoolService,
        IFileCopyService fileCopyService,
        ILogger<EpisodeDownloadService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _scopeFactory = scopeFactory;
        _mediaPoolService = mediaPoolService;
        _fileCopyService = fileCopyService;
        _logger = logger;
    }

    public async Task<string?> DownloadAsync(
        PodcastEpisode episode,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (episode.LocalPath is { Length: > 0 } existing && File.Exists(existing))
        {
            return existing;
        }

        await using var scope = _scopeFactory.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IPodcastRepository>();

        var poolId = await repository.GetFeedPoolAsync(episode.FeedId, cancellationToken);
        var directory = GetDownloadDirectory(episode.FeedId, poolId);
        if (directory is null)
        {
            _logger.LogWarning(
                "[Podcast] Cannot download {Episode}: feed {FeedId} has no resolvable media pool",
                episode.Name, episode.FeedId);
            return null;
        }

        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, BuildFileName(episode));

        try
        {
            var client = _httpClientFactory.CreateClient(PodcastHttpClient.Name);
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
            _logger.LogWarning(ex, "[Podcast] Download failed for {Episode}", episode.Name);
            return null;
        }
    }

    public void DeleteDownloads(Guid feedId, MediaPoolId? poolId)
    {
        var directory = GetDownloadDirectory(feedId, poolId);
        if (directory is null)
        {
            return;
        }

        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, true);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[Podcast] Failed to delete downloads for feed {FeedId}", feedId);
        }
    }

    public string? GetDownloadDirectory(Guid feedId, MediaPoolId? poolId)
    {
        if (poolId is not { } id || _mediaPoolService.GetById(id) is not { } pool)
        {
            return null;
        }

        return Path.Combine(pool.RootPath, "Podcasts", feedId.ToString());
    }

    public async Task<bool> MoveFeedToPoolAsync(
        Guid feedId,
        MediaPoolId newPoolId,
        IProgress<FileCopyProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IPodcastRepository>();

        var feed = await repository.GetFeedAsync(feedId, cancellationToken);
        if (feed is null)
        {
            return false;
        }

        if (feed.DownloadPoolId == newPoolId)
        {
            return true;
        }

        var newDir = GetDownloadDirectory(feedId, newPoolId);
        if (newDir is null)
        {
            _logger.LogWarning("[Podcast] Cannot move feed {FeedId}: target pool {Pool} is unresolvable",
                feedId, newPoolId);
            return false;
        }

        var oldDir = GetDownloadDirectory(feedId, feed.DownloadPoolId);

        // Physically relocate whatever has been downloaded. Empty/absent source is a no-op copy.
        if (oldDir is not null)
        {
            var result = await _fileCopyService.CopyDirectoryAsync(
                oldDir,
                newDir,
                new FileCopyOptions
                {
                    DeleteSourceOnSuccess = true
                },
                progress,
                cancellationToken);

            if (!result.Success)
            {
                return false;
            }
        }

        // Re-point downloaded episodes at their new home (files keep their names within the feed dir).
        var newLocalPaths = feed.Episodes
            .Where(e => e.LocalPath is { Length: > 0 })
            .ToDictionary(e => e.Id, e => Path.Combine(newDir, Path.GetFileName(e.LocalPath!)));

        await repository.RelocateFeedAsync(feedId, newPoolId, newLocalPaths, cancellationToken);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork<PodcastContext>>()
            .SaveChangesAsync(cancellationToken);
        return true;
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
            _logger.LogWarning(ex, "[Podcast] Failed to delete partial download {Path}", path);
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