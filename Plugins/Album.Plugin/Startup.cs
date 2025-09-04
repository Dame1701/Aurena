// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Services;
using Album.Plugin.ViewModels;
using Audora.Controls;
using Audora.Controls.MediaPlugins;
using Microsoft.Extensions.DependencyInjection;

namespace Album.Plugin;

public static class Startup
{
    public static void RegisterPluginServices(ServiceCollection services)
    {
        services.AddSingleton<IAlbumArtworkCacheService, AlbumArtworkCacheService>();
        services.AddSingleton<IAlbumPluginViewModel, AlbumsPluginViewModel>();
        services.AddSingleton<IMediaPluginViewModel>(sp => sp.GetRequiredService<IAlbumPluginViewModel>());
    }
}