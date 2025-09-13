// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Controls.Extensions;
using Audora.Interfaces;
using Audora.ViewModels.MediaPlugins;
using Avalonia.Controls.Templates;
using Microsoft.Extensions.DependencyInjection;
using Podcast.Plugin.ViewModels;
using Podcast.Plugin.Views;

namespace Podcast.Plugin;

public class RegisterPlugin : IPluginRegistration
{
    public void RegisterServices(ServiceCollection services)
    {
        services.AddSingleton<PodcastsPluginViewModel>();
        services.AddSingleton<IMediaPluginViewModel>(sp => sp.GetRequiredService<PodcastsPluginViewModel>());
    }
    
    public void RegisterDataTemplates(DataTemplates globalDataTemplates)
    {
        globalDataTemplates.RegisterTemplate(typeof(PodcastsPluginViewModel), typeof(PodcastsPluginView));
    }
}