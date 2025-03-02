// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MusicPlayer.Core;
using MusicPlayer.Core.MessageBus;
using MusicPlayer.Core.Repositories;
using MusicPlayer.Core.Services;
using MusicPlayer.Infrastructure.MessageBus;
using MusicPlayer.Infrastructure.Services;

namespace MusicPlayer.Infrastructure;

public static class ServiceCollectionExtensions
{
    public static void AddInfrastructure(this IServiceCollection services)
    {
        services
            .AddDbContext<MusicCollectionContext>()
            .AddSingleton(new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
            })
            .AddHttpClient()
            .AddScoped<DbContext>(sp => sp.GetRequiredService<MusicCollectionContext>());
    }

    public static void AddServices(this IServiceCollection services)
    {
        services
            .AddSingleton<IMemoryMessageBus, WeakMemoryMessageBus>()
            .AddSingleton<IAlbumRepository, AlbumRepository>()
            .AddSingleton<IArtworkService, ArtworkService>()
            .AddSingleton<IMediaPlayerEngine, MediaPlayerEngine>()
            .AddSingleton<IMediaLibrary, MediaLibrary>()
            .AddSingleton<ISearchService, SearchService>();
    }

    public static void AddCaches(this IServiceCollection services)
    {
        services.AddMemoryCache();
    }
}