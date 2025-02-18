using Microsoft.Extensions.DependencyInjection;
using MusicPlayer.Domain;
using MusicPlayer.Infrastructure.Services;

namespace MusicPlayer.Infrastructure;

public static class ServiceCollectionExtensions
{
    public static void AddInfrastructure(this IServiceCollection collection)
    {
        collection.AddSingleton<IMediaPlayerEngine, MediaPlayerEngine>();
    }
}