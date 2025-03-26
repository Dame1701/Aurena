// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Cache;
using Audora.Services;
using Audora.ViewModels;
using Audora.ViewModels.MediaPools;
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
    }

    public static void AddMediaPlugins(this IServiceCollection services)
    {
        services.AddSingleton<IAlbumPluginViewModel, AlbumsPluginViewModel>();
        services.AddSingleton<IPodcastsPluginViewModel, PodcastsPluginViewModel>();
        services.AddSingleton<IPlaylistPluginViewModel, PlaylistsPluginViewModel>();
        
        services.AddSingleton<IMediaPluginViewModel>(sp => sp.GetRequiredService<IAlbumPluginViewModel>());
        services.AddSingleton<IMediaPluginViewModel>(sp => sp.GetRequiredService<IPodcastsPluginViewModel>());
        services.AddSingleton<IMediaPluginViewModel>(sp => sp.GetRequiredService<IPlaylistPluginViewModel>());
        
        
        services.AddSingleton<IAudioProcessingEditorViewModel, AudioProcessingEditorViewModel>();
        services.AddSingleton<IMediaPoolsEditorViewModel, MediaPoolsEditorViewModel>();
        services.AddSingleton<IPlaylistEditorViewModel, PlaylistsEditorViewModel>();
        services.AddSingleton<ISettingdEditorViewModel, SettingsEditorViewModel>();
        
        services.AddSingleton<IEditorViewModel>(sp => sp.GetRequiredService<IAudioProcessingEditorViewModel>());
        services.AddSingleton<IEditorViewModel>(sp => sp.GetRequiredService<IMediaPoolsEditorViewModel>());
        services.AddSingleton<IEditorViewModel>(sp => sp.GetRequiredService<IPlaylistEditorViewModel>());
        services.AddSingleton<IEditorViewModel>(sp => sp.GetRequiredService<ISettingdEditorViewModel>());
    }
}