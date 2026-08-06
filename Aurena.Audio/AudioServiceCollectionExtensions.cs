// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Audio.Engines;
using Aurena.Audio.GStreamer;
using Aurena.Audio.Pcm;
using Aurena.Core;
using Aurena.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aurena.Audio;

public static class AudioServiceCollectionExtensions
{
    /// <summary>
    ///     Eagerly resolves audio-layer singletons that only do work by subscribing to the bus in their
    ///     constructor (so nothing else pulls them in). Call once at startup after the provider is built.
    ///     Keeps those types internal to this assembly rather than exposing them just to be activated.
    /// </summary>
    public static void ActivateAudioServices(this IServiceProvider services)
    {
        _ = services.GetRequiredService<AutoEqualiserCoordinator>();
        _ = services.GetRequiredService<LoudnessGainCoordinator>();
    }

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
        services.AddSingleton<GStreamerEqualiserController>();
        services.AddSingleton<AutoEqualiserCoordinator>();
        services.AddSingleton(sp => new GStreamerPcmBridgeFactory(
            sp.GetRequiredService<GStreamerRuntime>(),
            sp.GetRequiredService<GStreamerEqualiserController>(),
            sp.GetRequiredService<GStreamerSpectrumProcessor>(),
            sp.GetRequiredService<ILogger<GStreamerPcmBridge>>()));
        services.AddSingleton(sp =>
            sp.GetRequiredService<GStreamerPcmBridgeFactory>().Create(44100, 2));
        services.AddSingleton<IPcmBridge>(sp => sp.GetRequiredService<GStreamerPcmBridge>());
        services.AddSingleton<ILoudnessAnalyser, GStreamerLoudnessAnalyser>();
        services.AddSingleton<CrossfadeOrchestrator>();

        services.AddSingleton<IMediaPlayerEngine, RoutingMediaPlayerEngine>();

        services.AddSingleton<IAudioPlayService, AudioPlayService>();
        services.AddSingleton<LoudnessGainCoordinator>();

        return services;
    }
}