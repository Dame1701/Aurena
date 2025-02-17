using Microsoft.Extensions.DependencyInjection;
using MusicPlayer.ViewModels;

namespace MusicPlayer;

public static class ServiceCollectionExtensions
{
    public static void AddCommonServices(this IServiceCollection collection)
    {
        collection.AddSingleton<IMediaPlayerEngine, MediaPlayerEngine>();
        collection.AddTransient<MainWindowViewModel>();
        collection.AddTransient<PlayerTransportViewModel>();
    }
}