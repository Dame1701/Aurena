// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.TypedIds;
using Podcast.Plugin.Models;

namespace Podcast.Plugin.Data.Repository;

public interface IPodcastRepository
{
    Task<IReadOnlyList<PodcastFeed>> GetSubscriptionsAsync(CancellationToken cancellationToken = default);

    Task<PodcastFeed?> GetFeedAsync(Guid collectionId, CancellationToken cancellationToken = default);

    Task<bool> IsSubscribedAsync(string feedUrl, CancellationToken cancellationToken = default);

    Task<PodcastFeed> SubscribeAsync(PodcastFeed feed, CancellationToken cancellationToken = default);

    Task UnsubscribeAsync(Guid collectionId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PodcastEpisode>> SyncEpisodesAsync(
        Guid collectionId, PodcastFeed freshFeed, CancellationToken cancellationToken = default);

    Task SetEpisodeLocalPathAsync(TrackId episodeId, string localPath, CancellationToken cancellationToken = default);

    Task<ListenState?> GetListenStateAsync(string episodeGuid, CancellationToken cancellationToken = default);

    Task SaveListenStateAsync(ListenState state, CancellationToken cancellationToken = default);
}
