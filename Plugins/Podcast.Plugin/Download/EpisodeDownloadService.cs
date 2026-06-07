// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Podcast.Plugin.Data.Repository;
using Podcast.Plugin.Models;
using Podcast.Plugin.Settings;

namespace Podcast.Plugin.Download;

internal sealed class EpisodeDownloadService : IEpisodeDownloadService
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly PodcastSettings _settings;
    private readonly ILogger<EpisodeDownloadService> _logger;

    public EpisodeDownloadService(
        IHttpClientFactory httpClientFactory,
        IServiceScopeFactory scopeFactory,
        PodcastSettings settings,
        ILogger<EpisodeDownloadService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _scopeFactory = scopeFactory;
        _settings = settings;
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

        var directory = Path.Combine(ResolveBaseDirectory(), episode.FeedId.ToString());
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

            await using var scope = _scopeFactory.CreateAsyncScope();
            var repository = scope.ServiceProvider.GetRequiredService<IPodcastRepository>();
            await repository.SetEpisodeLocalPathAsync(episode.Id, path, cancellationToken);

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

    public void DeleteDownloads(Guid feedId)
    {
        try
        {
            var directory = Path.Combine(ResolveBaseDirectory(), feedId.ToString());
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[Podcast] Failed to delete downloads for feed {FeedId}", feedId);
        }
    }

    private string ResolveBaseDirectory()
    {
        return string.IsNullOrWhiteSpace(_settings.DownloadDirectory)
            ? Path.Combine(AudoraPaths.DataDirectory, "Podcasts")
            : _settings.DownloadDirectory;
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
