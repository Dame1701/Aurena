// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core;
using Audora.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Audora.Audio;

public static class AudioServiceCollectionExtensions
{
    /// <summary>
    ///     Registers the GStreamer-backed audio engine: the native runtime, the PCM bridge and
    ///     its processors, the crossfade orchestrator, and the routing engine + play service.
    ///     Depends on the settings singletons (crossfade, VU meter, media engine) being
    ///     registered separately — call after the host settings are added.
    /// </summary>
    public static IServiceCollection AddAudioEngine(this IServiceCollection services)
    {
        services.AddSingleton<GStreamerRuntime>();
        services.AddSingleton<IAudioRuntime>(sp => sp.GetRequiredService<GStreamerRuntime>());
        services.AddSingleton<GStreamerSpectrumProcessor>();
        services.AddSingleton<GStreamerEqualizerController>();
        services.AddSingleton(sp => new GStreamerPcmBridgeFactory(
            sp.GetRequiredService<GStreamerRuntime>(),
            sp.GetRequiredService<GStreamerEqualizerController>(),
            sp.GetRequiredService<GStreamerSpectrumProcessor>(),
            sp.GetRequiredService<ILogger<GStreamerPcmBridge>>()));
        services.AddSingleton(sp =>
            sp.GetRequiredService<GStreamerPcmBridgeFactory>().Create(44100, 2));
        services.AddSingleton<IPcmBridge>(sp => sp.GetRequiredService<GStreamerPcmBridge>());
        services.AddSingleton<CrossfadeOrchestrator>();

        services.AddSingleton<IMediaPlayerEngine, RoutingMediaPlayerEngine>();

        services.AddSingleton<IAudioPlayService, AudioPlayService>();

        return services;
    }
}
