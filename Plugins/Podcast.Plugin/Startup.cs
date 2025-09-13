// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.ViewModels.MediaPlugins;
using Microsoft.Extensions.DependencyInjection;
using Podcast.Plugin.ViewModels;

namespace Podcast.Plugin;

public static class Startup
{
    public static void RegisterPluginServices(ServiceCollection services)
    {
        services.AddSingleton<PodcastsPluginViewModel>();
        services.AddSingleton<IMediaPluginViewModel>(sp => sp.GetRequiredService<PodcastsPluginViewModel>());
    }
}