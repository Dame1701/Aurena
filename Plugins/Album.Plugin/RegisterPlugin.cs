// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Services;
using Audora.Controls.Extensions;
using Audora.Core;
using Audora.Interfaces;
using Audora.ViewModels.MediaPlugins;
using Avalonia.Controls.Templates;
using Microsoft.Extensions.DependencyInjection;

namespace Album.Plugin;

public class RegisterPlugin : IPluginRegistration
{
    public void RegisterServices(ServiceCollection services)
    {
        services.AddSingleton<AlbumsPluginViewModel>();
        services.AddSingleton<IMediaPluginViewModel>(sp => sp.GetRequiredService<AlbumsPluginViewModel>());
        services.AddSingleton<ITrackStore>(sp => sp.GetRequiredService<AlbumsPluginViewModel>());
        
        services.AddSingleton<IAlbumArtworkCacheService, AlbumArtworkCacheService>();
    }
    
    public void RegisterDataTemplates(DataTemplates globalDataTemplates)
    {
        globalDataTemplates.RegisterTemplate(typeof(AlbumsPluginViewModel), typeof(AlbumsPluginView));
    }
}