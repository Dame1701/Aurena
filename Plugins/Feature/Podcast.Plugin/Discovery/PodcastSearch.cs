// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.Extensions.Logging;

namespace Podcast.Plugin.Discovery;

internal sealed class PodcastSearch : IPodcastSearch
{
    private readonly ILogger<PodcastSearch> _logger;
    private readonly IReadOnlyList<IPodcastDirectory> _providers;

    public PodcastSearch(IEnumerable<IPodcastDirectory> providers, ILogger<PodcastSearch> logger)
    {
        _providers = providers.OrderByDescending(p => p.Priority).ToList();
        _logger = logger;
    }

    public async Task<IReadOnlyList<PodcastSearchResult>> SearchAsync(
        string term, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(term))
        {
            return [];
        }

        foreach (var provider in _providers.Where(p => p.IsConfigured))
        {
            var results = await provider.SearchAsync(term, cancellationToken);
            if (results.Count > 0)
            {
                return results;
            }

            _logger.LogInformation("[Podcast] {Provider} returned no results for '{Term}', trying next", provider.Name,
                term);
        }

        return [];
    }
}