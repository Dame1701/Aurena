// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Remote;
using Aurena.Core.Remote.Dtos;
using Microsoft.Extensions.DependencyInjection;
using Podcast.Plugin.Data.Models;
using Podcast.Plugin.Data.Repository;

namespace Podcast.Plugin.Podcasts;

// Surfaces subscribed podcast feeds to the remote web search. Podcasts have no Lucene index (the
// subscription set is small), so this filters the feed rows in memory. Emits the "podcast" result
// type; episodes are not separately searchable.
internal sealed class PodcastRemoteSearchProvider(IServiceScopeFactory scopeFactory) : IRemoteSearchProvider
{
    public string ProviderName => "Podcasts";

    public async Task<IEnumerable<RemoteSearchResult>> SearchAsync(string query, CancellationToken ct = default)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IPodcastRepository>();
        var feeds = await repo.GetSubscriptionsAsync(ct);

        return feeds
            .Where(f => Matches(f, query))
            .Select(f => new RemoteSearchResult(
                f.CollectionId.ToString(),
                "podcast",
                f.Name,
                f.Artist is { Length: > 0 } ? f.Artist : null,
                f.Category))
            .ToList();
    }

    private static bool Matches(PodcastFeed feed, string query) =>
        feed.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
        || feed.Artist.Contains(query, StringComparison.OrdinalIgnoreCase)
        || (feed.Category?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false);
}