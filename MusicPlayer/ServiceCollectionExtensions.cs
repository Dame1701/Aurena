// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using MusicPlayer.Services;
using MusicPlayer.ViewModels;

namespace MusicPlayer;

public static class ServiceCollectionExtensions
{
    public static void AddUiServices(this IServiceCollection services)
    {
        services.AddSingleton<IDispatcher>(Dispatcher.UIThread);
        services.AddSingleton<IAlbumPlayService, AlbumPlayService>();
    }
    
    public static void AddViewModels(this IServiceCollection services)
    {
        services.AddSingleton<MainWindowViewModel>();
        services.AddSingleton<PlayerTransportViewModel>();
        services.AddSingleton<AlbumTrackListSwitcherViewModel>();
        services.AddSingleton<AlbumListViewModel>();
        services.AddSingleton<TrackListViewModel>();
        services.AddTransient<AlbumViewModel>();
    }
}