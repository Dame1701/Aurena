// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Plugins.Abstractions;
using Aurena.UI;
using Aurena.UI.Extensions;
using Avalonia.Controls.Templates;
using JetBrains.Annotations;
using Microsoft.Extensions.DependencyInjection;
using Podcast.Plugin.Artwork;
using Podcast.Plugin.Data;
using Podcast.Plugin.Discovery;
using Podcast.Plugin.Download;
using Podcast.Plugin.Episodes;
using Podcast.Plugin.Feeds;
using Podcast.Plugin.Podcasts;
using Podcast.Plugin.Relocation;
using Podcast.Plugin.Settings;
using Podcast.Plugin.Shared;

namespace Podcast.Plugin;

[UsedImplicitly]
public class RegisterPlugin : IPluginRegistration, IPluginViewRegistration
{
    public void RegisterServices(IServiceCollection services)
    {
        services
            .AddPodcastHttpClient()
            .AddPodcastSettings()
            .AddDataServices()
            .AddFeedServices()
            .AddDiscoveryServices()
            .AddDownloadServices()
            .AddRelocationServices()
            .AddArtworkServices()
            .AddPodcastServices()
            .AddEpisodeServices();
    }

    public void RegisterDataTemplates(DataTemplates globalDataTemplates)
    {
        globalDataTemplates.RegisterTemplate(typeof(PodcastsPluginViewModel), typeof(PodcastsPluginView));
        globalDataTemplates.RegisterTemplate(typeof(PodcastSearchResultsViewModel), typeof(PodcastSearchResultsView));
        globalDataTemplates.RegisterTemplate(typeof(PodcastDetailsViewModel), typeof(PodcastDetailsView));
        globalDataTemplates.RegisterTemplate(typeof(PodcastSettingsEditorViewModel), typeof(PodcastSettingsEditorView));
    }
}