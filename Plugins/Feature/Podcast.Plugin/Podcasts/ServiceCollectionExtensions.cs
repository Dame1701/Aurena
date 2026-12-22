// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Remote;
using Aurena.Extensibility;
using Aurena.UI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Podcast.Plugin.Artwork;
using Podcast.Plugin.Badges;
using Podcast.Plugin.Search;

namespace Podcast.Plugin.Podcasts;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddPodcastServices(this IServiceCollection services)
    {
        return services
            .AddSingleton<IRemoteSearchProvider, PodcastRemoteSearchProvider>()
            // Surfaces subscribed shows + downloaded episodes in the host's global library search.
            .AddSingleton<IGlobalSearchProvider, PodcastGlobalSearchProvider>()
            // Declares the plugin's episode-format + "Podcast" badges into the host's central IBadgeRegistry.
            .AddSingleton<IBadgeCatalogContributor, PodcastBadgeContributor>()
            // Lets remote browse/play resolve a podcast feed to its hydrated episodes, and serves the
            // feed cover to the remote artwork endpoint. Hosted so its summary cache loads at startup.
            .AddSingleton<PodcastTrackStore>()
            .AddSingleton<ITrackStore>(sp => sp.GetRequiredService<PodcastTrackStore>())
            .AddHostedService(sp => sp.GetRequiredService<PodcastTrackStore>())
            // Per-feed view model: artwork cache from DI, runtime feed + callbacks from the grid VM.
            .AddSingleton<PodcastFeedViewModelFactory>(sp =>
            {
                var artworkCache = sp.GetRequiredService<IPodcastArtworkCache>();
                var logger = sp.GetRequiredService<ILogger<PodcastFeedViewModel>>();
                return (feed, onSelect, onUnsubscribe, onChangeMediaPool, getMediaPools, onRevealLocation) =>
                    new PodcastFeedViewModel(
                        feed, onSelect, onUnsubscribe, onChangeMediaPool, getMediaPools, onRevealLocation,
                        artworkCache, logger);
            })
            .AddSingleton<PodcastsPluginViewModel>()
            .AddSingleton<MediaPluginViewModel>(sp => sp.GetRequiredService<PodcastsPluginViewModel>())
            .AddSingleton<PodcastMediaLibrary>()
            .AddHostedService<PodcastMediaLibrary>(sp => sp.GetRequiredService<PodcastMediaLibrary>());
    }
}