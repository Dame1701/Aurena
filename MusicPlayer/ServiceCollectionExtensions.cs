using Microsoft.Extensions.DependencyInjection;
using MusicPlayer.ViewModels;

namespace MusicPlayer;

public static class ServiceCollectionExtensions
{
    public static void AddViewModels(this IServiceCollection collection)
    {
        collection.AddTransient<MainWindowViewModel>();
        collection.AddTransient<PlayerTransportViewModel>();
    }
}