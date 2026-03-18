// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;
using Audora.Core.Configuration;
using Audora.Core.MessageBus;
using Audora.Core.Services;
using Audora.Infrastructure.MessageBus;
using Audora.Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Audora.Core.Serializers;

namespace Audora.Infrastructure;

public static class ServiceCollectionExtensions
{
    public static void AddInfrastructure(this IServiceCollection services)
    {
        services
            .AddSingleton(new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            })
            .AddHttpClient();
    }

    public static void AddServices(this IServiceCollection services, IConfiguration configuration)
    {
        // Register message bus and serializer
        services
            .AddSingleton<IMemoryMessageBus, WeakMemoryMessageBus>()
            .AddSingleton<IMessageSerializer<byte[]>, MessagePackSerializer>()
            .AddSingleton<SettingsPersistenceService>();

        // Register media engine based on configuration
        var mediaEngineSettings = configuration
            .GetSection(MediaEngineSettings.SectionName)
            .Get<MediaEngineSettings>() ?? new MediaEngineSettings();

        var crossfadeSettings = configuration
            .GetSection(CrossfadeSettings.SectionName)
            .Get<CrossfadeSettings>() ?? new CrossfadeSettings();

        services.AddSingleton(mediaEngineSettings);
        services.AddSingleton(crossfadeSettings);

        var engineType = Enum.TryParse<MediaEngineType>(mediaEngineSettings.Engine, ignoreCase: true, out var parsed)
            ? parsed
            : MediaEngineType.VLC;

        switch (engineType)
        {
            case MediaEngineType.GStreamer:
                services.AddSingleton<IMediaPlayerEngine, GStreamerMediaPlayerEngine>();
                break;
            case MediaEngineType.VLC:
            default:
                services.AddSingleton<IMediaPlayerEngine, VlcMediaPlayerEngine>();
                break;
        }
    }
}