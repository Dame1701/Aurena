// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using Aurena.Core.Services.RateLimiting;
using Microsoft.Extensions.Logging;
using Podcast.Plugin.Shared;

namespace Podcast.Plugin.Discovery;

internal sealed class ITunesSearchDirectory(IHttpClientFactory httpClientFactory,
    IRateLimiterRegistry rateLimiters,
    ILogger<ITunesSearchDirectory> logger) : IPodcastDirectory
{

    public string Name => "iTunes";

    public int Priority => 10;

    public bool IsConfigured => true;

    public async Task<IReadOnlyList<PodcastSearchResult>> SearchAsync(
        string term, CancellationToken cancellationToken = default)
    {
        try
        {
            var client = httpClientFactory.CreateClient(PodcastHttpClient.Name);
            var url = $"https://itunes.apple.com/search?media=podcast&limit=50&term={Uri.EscapeDataString(term)}";

            var response = await rateLimiters.Get(WellKnownRateLimits.ITunes.Key).ExecuteAsync(async ct =>
            {
                await using var stream = await client.GetStreamAsync(url, ct);
                return await JsonSerializer.DeserializeAsync(
                    stream, PodcastJsonContext.Default.ITunesSearchResponse, ct);
            }, cancellationToken);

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
            logger.LogWarning(ex, "[Podcast] iTunes search failed for '{Term}'", term);
            return [];
        }
    }
}