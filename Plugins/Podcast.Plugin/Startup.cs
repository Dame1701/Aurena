// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Controls.MediaPlugins;
using Microsoft.Extensions.DependencyInjection;
using Podcast.Plugin.ViewModels;

namespace Podcast.Plugin;

public static class Startup
{
    public static void RegisterPluginServices(ServiceCollection services)
    {
        services.AddSingleton<IPodcastsPluginViewModel, PodcastsPluginViewModel>();
        services.AddSingleton<IMediaPluginViewModel>(sp => sp.GetRequiredService<IPodcastsPluginViewModel>());
    }
}