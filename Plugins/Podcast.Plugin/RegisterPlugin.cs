// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.UI;
using Aurena.UI.Editors;
using Aurena.UI.Extensions;
using Avalonia.Controls.Templates;
using JetBrains.Annotations;
using Microsoft.Extensions.DependencyInjection;
using Podcast.Plugin.Artwork;
using Podcast.Plugin.Data;
using Podcast.Plugin.Detail;
using Podcast.Plugin.Discovery;
using Podcast.Plugin.Download;
using Podcast.Plugin.Feeds;
using Podcast.Plugin.Files;
using Podcast.Plugin.Settings;
using Podcast.Plugin.Subscriptions;

namespace Podcast.Plugin;

[UsedImplicitly]
public class RegisterPlugin : IPluginRegistration
{
    public void RegisterServices(ServiceCollection services)
    {
        services
            .AddPodcastHttpClient()
            .AddPodcastSettings()
            .AddDataServices()
            .AddFeedServices()
            .AddDiscoveryServices()
            .AddDownloadServices()
            .AddFileServices()
            .AddArtworkServices()
            .AddSubscriptionServices()
            // Per-feed view model: artwork cache from DI, runtime feed + callbacks from the grid VM.
            .AddSingleton<PodcastFeedViewModelFactory>(sp =>
            {
                var artworkCache = sp.GetRequiredService<IPodcastArtworkCache>();
                return (feed, onSelect, onUnsubscribe, onChangeMediaPool, getMediaPools, onRevealLocation) =>
                    new PodcastFeedViewModel(
                        feed, onSelect, onUnsubscribe, onChangeMediaPool, getMediaPools, onRevealLocation,
                        artworkCache);
            })
            .AddSingleton<PodcastSearchResultsViewModel>()
            .AddSingleton<PodcastDetailsViewModel>()
            .AddSingleton<PodcastsPluginViewModel>()
            .AddSingleton<MediaPluginViewModel>(sp => sp.GetRequiredService<PodcastsPluginViewModel>())
            .AddSingleton<PodcastSettingsEditorViewModel>()
            .AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<PodcastSettingsEditorViewModel>());
    }

    public void RegisterDataTemplates(DataTemplates globalDataTemplates)
    {
        globalDataTemplates.RegisterTemplate(typeof(PodcastsPluginViewModel), typeof(PodcastsPluginView));
        globalDataTemplates.RegisterTemplate(typeof(PodcastSearchResultsViewModel), typeof(PodcastSearchResultsView));
        globalDataTemplates.RegisterTemplate(typeof(PodcastDetailsViewModel), typeof(PodcastDetailsView));
        globalDataTemplates.RegisterTemplate(typeof(PodcastSettingsEditorViewModel), typeof(PodcastSettingsEditorView));
    }
}