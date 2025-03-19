// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;
using Audora.Core.MessageBus;
using Audora.Core.Repositories;
using Audora.Core.Services;
using Audora.Infrastructure.MessageBus;
using Audora.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Audora.Core.Serializers;

namespace Audora.Infrastructure;

public static class ServiceCollectionExtensions
{
    public static void AddInfrastructure(this IServiceCollection services)
    {
        services
            .AddDbContext<MusicCollectionContext>()
            .AddSingleton(new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            })
            .AddHttpClient()
            .AddScoped<DbContext>(sp => sp.GetRequiredService<MusicCollectionContext>());
    }

    public static void AddServices(this IServiceCollection services)
    {
        services
            .AddSingleton<IMemoryMessageBus, WeakMemoryMessageBus>()
            .AddSingleton<IMessageSerializer<byte[]>, MessagePackSerializer>()
            .AddScoped<IAlbumRepository, AlbumRepository>()
            .AddScoped<IPlaylistRepository, PlaylistRepository>()
            .AddSingleton<IArtworkService, ArtworkService>()
            .AddSingleton<IMediaPlayerEngine, DummyMediaPlayerEngine>()
            .AddSingleton<IAlbumMediaLibrary, AlbumMediaLibrary>()
            .AddSingleton<IPlaylistMediaLibrary, PlaylistMediaLibrary>()
            .AddSingleton<ISearchService, SearchService>();
        
        services.AddSingleton<IMediaLibrary>(sp => sp.GetRequiredService<IAlbumMediaLibrary>());
        services.AddSingleton<IMediaLibrary>(sp => sp.GetRequiredService<IPlaylistMediaLibrary>());
    }
}