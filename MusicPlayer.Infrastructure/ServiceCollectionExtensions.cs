using Microsoft.Extensions.DependencyInjection;
using MusicPlayer.Core;
using MusicPlayer.Infrastructure.Services;

namespace MusicPlayer.Infrastructure;

public static class ServiceCollectionExtensions
{
    public static void AddInfrastructure(this IServiceCollection collection)
    {
        collection.AddSingleton<IAlbumRepository, AlbumRepository>();
        collection.AddSingleton<IMediaPlayerEngine, MediaPlayerEngine>();
        collection.AddSingleton<IMediaScanner, MediaScanner>();
    }
}