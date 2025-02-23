using Microsoft.Extensions.DependencyInjection;
using MusicPlayer.Core.Services;

namespace MusicPlayer.Core;

public static class ServiceCollectionExtensions
{
    public static void RegisterCoreServices(this IServiceCollection services)
    {
        services.AddSingleton<IAlbumService, AlbumService>();
    }
}