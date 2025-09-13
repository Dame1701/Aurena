// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Services;
using Audora.Controls;
using Audora.Controls.Extensions;
using Audora.Controls.MediaPlugins;
using Audora.Core;
using Audora.Interfaces;
using Audora.ViewModels.MediaPlugins;
using Avalonia.Controls.Templates;
using Microsoft.Extensions.DependencyInjection;

namespace Album.Plugin;

public static class Startup
{
    public static void RegisterPluginServices(ServiceCollection services)
    {
        services.AddSingleton<AlbumsPluginViewModel>();
        services.AddSingleton<IMediaPluginViewModel>(sp => sp.GetRequiredService<AlbumsPluginViewModel>());
        services.AddSingleton<ITrackStore>(sp => sp.GetRequiredService<AlbumsPluginViewModel>());
        
        services.AddSingleton<IAlbumArtworkCacheService, AlbumArtworkCacheService>();
    }
    
    public static void RegisterDataTemplates(DataTemplates globalDataTemplates)
    {
        globalDataTemplates.RegisterTemplate(typeof(AlbumsPluginViewModel), typeof(AlbumsPluginView));
    }
}