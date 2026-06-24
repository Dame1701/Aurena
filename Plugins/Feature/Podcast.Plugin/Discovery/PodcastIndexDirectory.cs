// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Aurena.Core.Services.RateLimiting;
using Microsoft.Extensions.Logging;
using Podcast.Plugin.Settings;

using Podcast.Plugin.Shared;

namespace Podcast.Plugin.Discovery;

internal sealed class PodcastIndexDirectory : IPodcastDirectory
{
    private const string BaseUrl = "https://api.podcastindex.org/api/1.0";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<PodcastIndexDirectory> _logger;
    private readonly IRateLimiterRegistry _rateLimiters;
    private readonly PodcastSettings _settings;

    public PodcastIndexDirectory(
        IHttpClientFactory httpClientFactory, PodcastSettings settings, IRateLimiterRegistry rateLimiters,
        ILogger<PodcastIndexDirectory> logger)
    {
        _httpClientFactory = httpClientFactory;
        _settings = settings;
        _rateLimiters = rateLimiters;
        _logger = logger;
    }

    public string Name => "Podcast Index";

    public int Priority => 100;

    public bool IsConfigured => _settings.HasPodcastIndexCredentials;

    public async Task<IReadOnlyList<PodcastSearchResult>> SearchAsync(
        string term, CancellationToken cancellationToken = default)
    {
        if (!IsConfigured)
        {
            return [];
        }

        try
        {
            var client = _httpClientFactory.CreateClient(PodcastHttpClient.Name);
            var url = $"{BaseUrl}/search/byterm?q={Uri.EscapeDataString(term)}";

            var response = await _rateLimiters.Get(WellKnownRateLimits.PodcastIndex.Key).ExecuteAsync(async ct =>
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                AddAuthHeaders(request);

                using var httpResponse = await client.SendAsync(request, ct);
                httpResponse.EnsureSuccessStatusCode();

                await using var stream = await httpResponse.Content.ReadAsStreamAsync(ct);
                return await JsonSerializer.DeserializeAsync(
                    stream, PodcastJsonContext.Default.PodcastIndexSearchResponse, ct);
            }, cancellationToken);

            if (response?.Feeds is null)
            {
                return [];
            }

            return response.Feeds
                .Where(f => !string.IsNullOrWhiteSpace(f.Url))
                .Select(f => new PodcastSearchResult(
                    f.Title ?? "Unknown Podcast",
                    f.Author ?? string.Empty,
                    f.Url!,
                    f.Image,
                    f.Id.ToString()))
                .ToList();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "[Podcast] Podcast Index search failed for '{Term}'", term);
            return [];
        }
    }

    private void AddAuthHeaders(HttpRequestMessage request)
    {
        var unixTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        var hash = ComputeAuthHash(_settings.ApiKey, _settings.ApiSecret, unixTime);

        request.Headers.TryAddWithoutValidation("X-Auth-Date", unixTime);
        request.Headers.TryAddWithoutValidation("X-Auth-Key", _settings.ApiKey);
        request.Headers.TryAddWithoutValidation("Authorization", hash);
    }

    internal static string ComputeAuthHash(string apiKey, string apiSecret, string unixTime)
    {
        var bytes = SHA1.HashData(Encoding.UTF8.GetBytes(apiKey + apiSecret + unixTime));
        return Convert.ToHexStringLower(bytes);
    }
}