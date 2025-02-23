using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using MusicPlayer.ViewModels;

namespace MusicPlayer;

public static class ServiceCollectionExtensions
{
    public static void AddViewModels(this IServiceCollection services)
    {
        services.AddSingleton(Dispatcher.UIThread);
        services.AddTransient<MainWindowViewModel>();
        services.AddSingleton<PlayerTransportViewModel>();
        services.AddTransient<AlbumTrackListSwitcherViewModel>();
    }
}