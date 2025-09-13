// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Controls.Extensions;
using Audora.ViewModels.MediaPlugins;
using Avalonia.Controls.Templates;
using Microsoft.Extensions.DependencyInjection;
using Podcast.Plugin.ViewModels;
using Podcast.Plugin.Views;

namespace Podcast.Plugin;

public static class Startup
{
    public static void RegisterPluginServices(ServiceCollection services)
    {
        services.AddSingleton<PodcastsPluginViewModel>();
        services.AddSingleton<IMediaPluginViewModel>(sp => sp.GetRequiredService<PodcastsPluginViewModel>());
    }
    
    public static void RegisterDataTemplates(DataTemplates globalDataTemplates)
    {
        globalDataTemplates.RegisterTemplate(typeof(PodcastsPluginViewModel), typeof(PodcastsPluginView));
    }
}