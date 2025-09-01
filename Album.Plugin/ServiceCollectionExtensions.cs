// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.ViewModels;
using Audora.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace Album.Plugin;

public static class ServiceCollectionExtensions
{
    public static void AddPluginServices(this IServiceCollection services)
    {
        services.AddSingleton<IAlbumPluginViewModel, AlbumsPluginViewModel>();
        services.AddSingleton<IMediaPluginViewModel>(sp => sp.GetRequiredService<IAlbumPluginViewModel>());
    }
}