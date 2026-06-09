// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Infrastructure.Services;
using Audora.UI;
using Audora.UI.Editors;
using Audora.UI.Extensions;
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
            .AddSingleton<ISettingsPersistenceContributor, PodcastSettingsContributor>()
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
