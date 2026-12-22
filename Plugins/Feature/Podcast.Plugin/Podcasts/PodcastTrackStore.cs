// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Podcast.Plugin.Data.Models;
using Podcast.Plugin.Data.Repository;
using Podcast.Plugin.Events;

namespace Podcast.Plugin.Podcasts;

// The podcast library's hook into the shared collection-hydration seam used by remote browse/play (and
// jukebox/Subsonic). Mirrors AlbumTrackStore: a resident cache of track-less feed summaries answers the
// synchronous GetItem (which the remote artwork endpoint reads for the feed cover), and GetHydratedItemAsync
// loads the feed with its episodes on demand. The resident set is loaded once at startup and refreshed
// whenever the library reports new episodes.
internal sealed class PodcastTrackStore : ITrackStore, IHostedService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly Lock _sync = new();

    // Track-less feed summaries (cover art / name), keyed by collection id. GetItem serves these.
    private Dictionary<Guid, PodcastFeed> _feeds = new();

    public PodcastTrackStore(IServiceScopeFactory scopeFactory, IMemoryMessageBus messageBus)
    {
        _scopeFactory = scopeFactory;
        // A new-episode refresh can subscribe a feed; keep the resident summaries current with it.
        messageBus.SubscribeAsync<PodcastLibraryUpdatedEvent>(_ => RefreshAsync());
    }

    public Task StartAsync(CancellationToken cancellationToken) => RefreshAsync();

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public TrackCollection? GetItem(Guid id)
    {
        lock (_sync)
        {
            return _feeds.GetValueOrDefault(id);
        }
    }

    public async Task<TrackCollection?> GetHydratedItemAsync(Guid id)
    {
        // Loads the feed with its episodes (or null when no podcast owns this id, which is how the remote
        // handlers route the request to the store that does).
        await using var scope = _scopeFactory.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IPodcastRepository>();
        return await repo.GetFeedAsync(id);
    }

    private async Task RefreshAsync()
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IPodcastRepository>();
        var subscriptions = await repo.GetSubscriptionsAsync();

        var feeds = subscriptions.ToDictionary(f => f.CollectionId);
        lock (_sync)
        {
            _feeds = feeds;
        }
    }
}