// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Extensibility;
using IconPacks.Avalonia.PhosphorIcons;
using Microsoft.Extensions.DependencyInjection;
using Podcast.Plugin.Badges;
using Podcast.Plugin.Data.Repository;

namespace Podcast.Plugin.Search;

// Contributes subscribed shows and downloaded episodes to the host's unified global search, so a podcast
// you actually have is findable alongside albums and retro. Queries the local podcast library (never the
// remote directory — that is the Podcasts tab's own discovery search), then maps the hits; the host merges
// and ranks across all providers, so this one neither sorts nor scores across sources.
internal sealed class PodcastGlobalSearchProvider(IServiceScopeFactory scopeFactory) : IGlobalSearchProvider
{
    // The Podcasts tab's identity glyph, shown on a coverless feed tile in global search — podcast tiles have
    // no cached-art resolver, so this is what a feed without downloaded show art displays.
    private static readonly string FeedIcon = nameof(PackIconPhosphorIconsKind.MicrophoneStage);

    public async Task<IReadOnlyList<GlobalSearchResult>> SearchAsync(
        string query, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return [];
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IPodcastRepository>();
        return Map(await repository.SearchLibraryAsync(query, cancellationToken));
    }

    // A feed hit opens the show with no focused episode; a downloaded-episode hit opens its feed focused on
    // the episode, badged with the episode file's format.
    internal static IReadOnlyList<GlobalSearchResult> Map(PodcastLibrarySearchResults results)
    {
        var mapped = new List<GlobalSearchResult>(results.Feeds.Count + results.Episodes.Count);

        foreach (var feed in results.Feeds)
        {
            mapped.Add(new GlobalSearchResult
            {
                Title = feed.Name,
                Subtitle = string.IsNullOrWhiteSpace(feed.Artist) ? null : feed.Artist,
                Badge = PodcastBadges.PodcastKind,
                CollectionId = feed.CollectionId,
                FallbackIcon = FeedIcon
            });
        }

        foreach (var episode in results.Episodes)
        {
            mapped.Add(new GlobalSearchResult
            {
                Title = episode.Title,
                Subtitle = episode.FeedName,
                Badge = PodcastBadges.Format(episode.Format),
                CollectionId = episode.FeedCollectionId,
                FocusTrackId = episode.EpisodeId
            });
        }

        return mapped;
    }
}