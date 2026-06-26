// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Remote;
using Aurena.UI;
using Microsoft.Extensions.DependencyInjection;
using Podcast.Plugin.Artwork;

namespace Podcast.Plugin.Podcasts;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddPodcastServices(this IServiceCollection services)
    {
        return services
            .AddSingleton<IRemoteSearchProvider, PodcastRemoteSearchProvider>()
            // Per-feed view model: artwork cache from DI, runtime feed + callbacks from the grid VM.
            .AddSingleton<PodcastFeedViewModelFactory>(sp =>
            {
                var artworkCache = sp.GetRequiredService<IPodcastArtworkCache>();
                return (feed, onSelect, onUnsubscribe, onChangeMediaPool, getMediaPools, onRevealLocation) =>
                    new PodcastFeedViewModel(
                        feed, onSelect, onUnsubscribe, onChangeMediaPool, getMediaPools, onRevealLocation,
                        artworkCache);
            })
            .AddSingleton<PodcastsPluginViewModel>()
            .AddSingleton<MediaPluginViewModel>(sp => sp.GetRequiredService<PodcastsPluginViewModel>())
            .AddSingleton<PodcastMediaLibrary>()
            .AddHostedService<PodcastMediaLibrary>(sp => sp.GetRequiredService<PodcastMediaLibrary>());
    }
}