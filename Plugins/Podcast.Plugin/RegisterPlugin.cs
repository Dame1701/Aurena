// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Controls.Extensions;
using Audora.Interfaces;
using Audora.ViewModels;
using Avalonia.Controls.Templates;
using JetBrains.Annotations;
using Microsoft.Extensions.DependencyInjection;
using Podcast.Plugin.ViewModels;
using Podcast.Plugin.Views;

namespace Podcast.Plugin;

[UsedImplicitly]
public class RegisterPlugin : IPluginRegistration
{
    public void RegisterServices(ServiceCollection services)
    {
        services
            .AddSingleton<PodcastsPluginViewModel>()
            .AddSingleton<MediaPluginViewModel>(sp => sp.GetRequiredService<PodcastsPluginViewModel>());
    }
    
    public void RegisterDataTemplates(DataTemplates globalDataTemplates)
    {
        globalDataTemplates.RegisterTemplate(typeof(PodcastsPluginViewModel), typeof(PodcastsPluginView));
    }
}