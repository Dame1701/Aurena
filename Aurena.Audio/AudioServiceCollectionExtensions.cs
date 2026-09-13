// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Audio.Engines;
using Aurena.Audio.GStreamer;
using Aurena.Audio.Pcm;
using Aurena.Audio.Playback;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Playback;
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
        _ = services.GetRequiredService<AudioOutputCoordinator>();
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
        // The device's own rate is a platform question GStreamer cannot answer — its sink takes any rate and
        // lets the OS convert. Selected like IShareMounter; platforms without a query report 0, which reads
        // as "unknown" everywhere rather than as a rate.
        if (OperatingSystem.IsMacOS())
        {
            services.AddSingleton<IOutputDeviceRate, MacOutputDeviceRate>();
        }
        else if (OperatingSystem.IsWindows())
        {
            services.AddSingleton<IOutputDeviceRate, WindowsOutputDeviceRate>();
        }
        else if (OperatingSystem.IsLinux())
        {
            services.AddSingleton<IOutputDeviceRate, LinuxOutputDeviceRate>();
        }
        else
        {
            services.AddSingleton<IOutputDeviceRate, NullOutputDeviceRate>();
        }

        // The last element in the pipeline, which is where the platforms part company: macOS and anything
        // without an exclusive path keep the ordinary sink, while Windows and Linux can open the device
        // exclusively to reach a chosen rate. Selected like IOutputDeviceRate above, and paired with it —
        // a platform claiming RequiresExclusiveOutput needs a factory that can deliver it.
        if (OperatingSystem.IsWindows())
        {
            services.AddSingleton<IAudioSinkFactory, WindowsAudioSinkFactory>();
        }
        else if (OperatingSystem.IsLinux())
        {
            services.AddSingleton<IAlsaDeviceLookup, PactlAlsaDeviceLookup>();
            services.AddSingleton<IAudioSinkFactory, LinuxAudioSinkFactory>();
        }
        else
        {
            services.AddSingleton<IAudioSinkFactory, SharedAudioSinkFactory>();
        }

        services.AddSingleton<AudioOutputCoordinator>();
        services.AddSingleton(sp => new GStreamerPcmBridgeFactory(
            sp.GetRequiredService<GStreamerRuntime>(),
            sp.GetRequiredService<GStreamerEqualiserController>(),
            sp.GetRequiredService<GStreamerSpectrumProcessor>(),
            sp.GetRequiredService<IAudioSinkFactory>(),
            sp.GetRequiredService<ILogger<GStreamerPcmBridge>>()));
        services.AddSingleton(sp =>
        {
            var output = sp.GetRequiredService<AudioOutputSettings>();
            // The bus starts at the default rate because nothing is playing yet — the first track moves it
            // to its own. Only the output pin comes from the settings.
            var bridge = sp.GetRequiredService<GStreamerPcmBridgeFactory>().Create(
                PcmFormat.DefaultBus,
                output.PinnedOutputRate(sp.GetRequiredService<IOutputDeviceRate>().CurrentSampleRate()));
            return bridge;
        });
        services.AddSingleton<IPcmBridge>(sp => sp.GetRequiredService<GStreamerPcmBridge>());
        services.AddSingleton<IPcmBusFormat>(sp => sp.GetRequiredService<GStreamerPcmBridge>());
        services.AddSingleton<IPcmOutputControl>(sp => sp.GetRequiredService<GStreamerPcmBridge>());
        services.AddSingleton<ILoudnessAnalyser, GStreamerLoudnessAnalyser>();
        services.AddSingleton<CrossfadeOrchestrator>();

        services.AddSingleton<IMediaPlayerEngine, RoutingMediaPlayerEngine>();

        // The "Up Next" queue: one shared instance behind IPlayQueue (the audio service installs it as the
        // permanent queue decorator; UI/remote enqueue into the same instance from Phase 3 on).
        services.AddSingleton<PlayQueueService>();
        services.AddSingleton<IPlayQueue>(sp => sp.GetRequiredService<PlayQueueService>());
        // Restores the queue on start and persists every change to the shared database (best-effort).
        services.AddHostedService<PlayQueuePersister>();

        services.AddSingleton<IAudioPlayService, AudioPlayService>();
        services.AddSingleton<LoudnessGainCoordinator>();

        return services;
    }
}