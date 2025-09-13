// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Controls.Extensions;
using Audora.Interfaces;
using Audora.ViewModels.MediaPlugins;
using Avalonia.Controls.Templates;
using Microsoft.Extensions.DependencyInjection;

namespace Playlist.Plugin;

public class RegisterPlugin : IPluginRegistration
{
    public void RegisterServices(ServiceCollection services)
    {
        services.AddSingleton<PlaylistsPluginViewModel>();
        services.AddSingleton<IMediaPluginViewModel>(sp => sp.GetRequiredService<PlaylistsPluginViewModel>());
    }
    
    public void RegisterDataTemplates(DataTemplates globalDataTemplates)
    {
        globalDataTemplates.RegisterTemplate(typeof(PlaylistsPluginViewModel), typeof(PlaylistsPluginView));
    }
}