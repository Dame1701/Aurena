// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Controls.Extensions;
using Audora.Interfaces;
using Audora.ViewModels.Editors;
using Audora.ViewModels.MediaPlugins;
using Avalonia.Controls.Templates;
using Microsoft.Extensions.DependencyInjection;
using Playlist.Plugin.Editor;

namespace Playlist.Plugin;

public class RegisterPlugin : IPluginRegistration
{
    public void RegisterServices(ServiceCollection services)
    {
        services.AddSingleton<PlaylistsPluginViewModel>();
        services.AddSingleton<IMediaPluginViewModel>(sp => sp.GetRequiredService<PlaylistsPluginViewModel>());
        
        services.AddSingleton<PlaylistsEditorViewModel>();
        services.AddSingleton<IEditorViewModel>(sp => sp.GetRequiredService<PlaylistsEditorViewModel>());
    }
    
    public void RegisterDataTemplates(DataTemplates globalDataTemplates)
    {
        globalDataTemplates.RegisterTemplate(typeof(PlaylistsPluginViewModel), typeof(PlaylistsPluginView));
        globalDataTemplates.RegisterTemplate(typeof(PlaylistsEditorViewModel), typeof(PlaylistsEditorView));
    }
}