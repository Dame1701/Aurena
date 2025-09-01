// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace Podcast.Plugin;

public static class Startup
{
    public static void RegisterPluginServices(ServiceCollection services)
    {
        services.AddSingleton<IPodcastsPluginViewModel, PodcastsPluginViewModel>();
        services.AddSingleton<IMediaPluginViewModel>(sp => sp.GetRequiredService<IPodcastsPluginViewModel>());
    }
}