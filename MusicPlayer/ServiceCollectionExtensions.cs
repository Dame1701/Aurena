using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using MusicPlayer.ViewModels;

namespace MusicPlayer;

public static class ServiceCollectionExtensions
{
    public static void AddViewModels(this IServiceCollection services)
    {
        services.AddSingleton(Dispatcher.UIThread);
        services.AddSingleton<MainWindowViewModel>();
        services.AddSingleton<PlayerTransportViewModel>();
        services.AddSingleton<AlbumTrackListSwitcherViewModel>();
        services.AddSingleton<AlbumListViewModel>();
        services.AddSingleton<TrackListViewModel>();
    }
}