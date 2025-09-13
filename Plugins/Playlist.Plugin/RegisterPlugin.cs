// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Controls.Extensions;
using Audora.Interfaces;
using Audora.ViewModels;
using Audora.ViewModels.Editors;
using Avalonia.Controls.Templates;
using JetBrains.Annotations;
using Microsoft.Extensions.DependencyInjection;
using Playlist.Plugin.Editor;

namespace Playlist.Plugin;

[UsedImplicitly]
public class RegisterPlugin : IPluginRegistration
{
    public void RegisterServices(ServiceCollection services)
    {
        services.AddSingleton<PlaylistsPluginViewModel>();
        services.AddSingleton<MediaPluginViewModel>(sp => sp.GetRequiredService<PlaylistsPluginViewModel>());
        
        services.AddSingleton<PlaylistsEditorViewModel>();
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<PlaylistsEditorViewModel>());
    }
    
    public void RegisterDataTemplates(DataTemplates globalDataTemplates)
    {
        globalDataTemplates.RegisterTemplate(typeof(PlaylistsPluginViewModel), typeof(PlaylistsPluginView));
        globalDataTemplates.RegisterTemplate(typeof(PlaylistsEditorViewModel), typeof(PlaylistsEditorView));
    }
}