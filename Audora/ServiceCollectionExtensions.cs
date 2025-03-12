// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Cache;
using Audora.Services;
using Audora.ViewModels;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;

namespace Audora;

public static class ServiceCollectionExtensions
{
    public static void AddUiServices(this IServiceCollection services)
    {
        services.AddSingleton<IDispatcher>(Dispatcher.UIThread);
        services.AddSingleton<IAlbumPlayService, AlbumPlayService>();
    }
    
    public static void AddViewModels(this IServiceCollection services)
    {
        services.AddSingleton<IAlbumArtworkCacheService, AlbumArtworkCacheService>();
        services.AddSingleton<MainWindowViewModel>();
        services.AddSingleton<PlayerTransportViewModel>();
        services.AddSingleton<MediaPluginsViewModel>();
        services.AddSingleton<TrackListViewModel>();
        services.AddSingleton<PlaylistEditorViewModel>();
        services.AddTransient<AlbumViewModel>();
    }

    public static void AddMediaPlugins(this IServiceCollection services)
    {
        services.AddSingleton<IMediaPluginViewModel, AlbumsPluginViewModel>();
        services.AddSingleton<IMediaPluginViewModel, PodcastsPluginViewModel>();
        services.AddSingleton<IMediaPluginViewModel, PlaylistsPluginViewModel>();
    }
}