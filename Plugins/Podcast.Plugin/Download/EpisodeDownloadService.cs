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

    public async Task<string?> DownloadAsync(PodcastEpisode episode, CancellationToken cancellationToken = default)
    {
        if (episode.LocalPath is { Length: > 0 } existing && File.Exists(existing))
        {
            return existing;
        }

        try
        {
            var directory = Path.Combine(ResolveBaseDirectory(), episode.FeedId.ToString());
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, BuildFileName(episode));

            var client = _httpClientFactory.CreateClient(PodcastHttpClient.Name);
            await using (var source = await client.GetStreamAsync(episode.EnclosureUrl, cancellationToken))
            await using (var target = File.Create(path))
            {
                await source.CopyToAsync(target, cancellationToken);
            }

            await using var scope = _scopeFactory.CreateAsyncScope();
            var repository = scope.ServiceProvider.GetRequiredService<IPodcastRepository>();
            await repository.SetEpisodeLocalPathAsync(episode.Id, path, cancellationToken);

            episode.LocalPath = path;
            return path;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "[Podcast] Download failed for {Episode}", episode.Name);
            return null;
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
