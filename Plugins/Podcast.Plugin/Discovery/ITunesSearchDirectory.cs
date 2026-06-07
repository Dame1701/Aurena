// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Podcast.Plugin.Discovery;

internal sealed class ITunesSearchDirectory : IPodcastDirectory
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<ITunesSearchDirectory> _logger;

    public ITunesSearchDirectory(IHttpClientFactory httpClientFactory, ILogger<ITunesSearchDirectory> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public string Name => "iTunes";

    public int Priority => 10;

    public bool IsConfigured => true;

    public async Task<IReadOnlyList<PodcastSearchResult>> SearchAsync(
        string term, CancellationToken cancellationToken = default)
    {
        try
        {
            var client = _httpClientFactory.CreateClient(PodcastHttpClient.Name);
            var url = $"https://itunes.apple.com/search?media=podcast&limit=50&term={Uri.EscapeDataString(term)}";

            await using var stream = await client.GetStreamAsync(url, cancellationToken);
            var response = await JsonSerializer.DeserializeAsync(
                stream, PodcastJsonContext.Default.ITunesSearchResponse, cancellationToken);

            if (response?.Results is null)
            {
                return [];
            }

            return response.Results
                .Where(r => !string.IsNullOrWhiteSpace(r.FeedUrl))
                .Select(r => new PodcastSearchResult(
                    r.CollectionName ?? "Unknown Podcast",
                    r.ArtistName ?? string.Empty,
                    r.FeedUrl!,
                    r.ArtworkUrl600,
                    r.CollectionId.ToString()))
                .ToList();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "[Podcast] iTunes search failed for '{Term}'", term);
            return [];
        }
    }
}
