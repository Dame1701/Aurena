// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;
using Podcast.Plugin.Data.Models;

namespace Podcast.Plugin.Data.Repository;

internal interface IPodcastRepository
{
    Task<IReadOnlyList<PodcastFeed>> GetSubscriptionsAsync(CancellationToken cancellationToken = default);

    // Matches subscribed feeds (by name/author) and downloaded episodes (by title) against the query, for
    // the host's global library search. Only downloaded episodes are surfaced. Empty for a blank query.
    Task<PodcastLibrarySearchResults> SearchLibraryAsync(string query, CancellationToken cancellationToken = default);

    Task<PodcastFeed?> GetFeedAsync(Guid collectionId, CancellationToken cancellationToken = default);

    Task<bool> IsSubscribedAsync(string feedUrl, CancellationToken cancellationToken = default);

    Task<PodcastFeed> SubscribeAsync(PodcastFeed feed, CancellationToken cancellationToken = default);

    Task UnsubscribeAsync(Guid collectionId, CancellationToken cancellationToken = default);

    Task<MediaPoolId?> GetFeedPoolAsync(Guid collectionId, CancellationToken cancellationToken = default);

    // Sets the feed's download pool and re-points the given episodes' local paths in one transaction,
    // after their files have been physically relocated.
    Task RelocateFeedAsync(
        Guid collectionId,
        MediaPoolId newPoolId,
        IReadOnlyDictionary<TrackId, string> newLocalPaths,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PodcastEpisode>> SyncEpisodesAsync(
        Guid collectionId, PodcastFeed freshFeed, CancellationToken cancellationToken = default);

    Task SetEpisodeLocalPathAsync(TrackId episodeId, string localPath, CancellationToken cancellationToken = default);

    Task<ListenState?> GetListenStateAsync(string episodeGuid, CancellationToken cancellationToken = default);

    Task SaveListenStateAsync(ListenState state, CancellationToken cancellationToken = default);
}