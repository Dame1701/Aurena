using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using MusicPlayer.ViewModels;

namespace MusicPlayer;

public static class ServiceCollectionExtensions
{
    public static void AddViewModels(this IServiceCollection collection)
    {
        collection.AddSingleton(Dispatcher.UIThread);
        collection.AddTransient<MainWindowViewModel>();
        collection.AddTransient<PlayerTransportViewModel>();
    }
}