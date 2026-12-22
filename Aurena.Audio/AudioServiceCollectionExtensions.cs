// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio.Engines;
using Aurena.Audio.GStreamer;
using Aurena.Audio.Pcm;
using Aurena.Audio.Playback;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.MessageBus;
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
    ///     Gives back the machine-wide audio state Aurena took — the output device's sample rate, its sample
    ///     width, its own volume, and the exclusive hold on it — and closes every path that could take it
    ///     again. Call once on the way out, before the windows come down.
    ///     <para>
    ///         Returns a <see cref="Task" /> because it is slow enough to be seen: the platform is asked to
    ///         move the hardware back and then polled until it settles, which on CoreAudio is a few hundred
    ///         milliseconds and is capped at just under a second. Run off the UI thread and awaited, that is
    ///         time the shutdown splash stays live and can say what is happening, rather than a freeze.
    ///     </para>
    ///     <para>
    ///         Does nothing if the audio layer was never activated (a quit during start-up), and is safe to
    ///         call twice — the process-exit backstop may still run after it.
    ///     </para>
    /// </summary>
    public static Task ReleaseAudioDevicesAsync(this IServiceProvider services)
    {
        // The coordinator is a singleton, so this hands back the live one — the same instance
        // ActivateAudioServices built, which is the one holding the device. It would *construct* one if
        // nothing had, which is why the caller skips this step entirely when start-up never finished:
        // building a coordinator here would take the device in order to give it straight back.
        if (services.GetService<AudioOutputCoordinator>() is not { } coordinator)
        {
            return Task.CompletedTask;
        }

        return Task.Run(coordinator.ShutDown);
    }

    /// <summary>
    ///     Registers the GStreamer-backed audio engine: the native runtime, the PCM bridge,
    ///     the crossfade orchestrator, and the routing engine + play service.
    ///     Depends on the settings singletons (crossfade, VU meter, media engine) being
    ///     registered separately — call after the host settings are added.
    /// </summary>
    public static IServiceCollection AddAudioEngine(this IServiceCollection services)
    {
        services.AddSingleton<GStreamerRuntime>();
        services.AddSingleton<IAudioRuntime>(sp => sp.GetRequiredService<GStreamerRuntime>());
        services.AddSingleton<GStreamerEqualiserController>();
        services.AddSingleton<AutoEqualiserCoordinator>();
        // The device's own rate is a platform question GStreamer cannot answer — its sink takes any rate and
        // lets the OS convert. Selected like IShareMounter; platforms without a query report 0, which reads
        // as "unknown" everywhere rather than as a rate.
        if (OperatingSystem.IsMacOS())
        {
            // Shared by the rate and the volume: both must ask about the device Aurena holds rather than
            // whichever one the system calls default, because taking a device can move the default off it.
            services.AddSingleton<MacHeldOutputDevice>();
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

        // The device's own volume, which only matters where bit-perfect output can hold the device and lock
        // the system's slider out — macOS today. Selected separately from the rate rather than folded into
        // it: they are different questions, and a platform can gain one without the other.
        if (OperatingSystem.IsMacOS())
        {
            services.AddSingleton<IOutputDeviceVolume, MacOutputDeviceVolume>();
        }
        else
        {
            services.AddSingleton<IOutputDeviceVolume, NullOutputDeviceVolume>();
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
        else if (OperatingSystem.IsMacOS())
        {
            // Still a shared open — but one that can be told WHICH device to open, which is what taking a
            // device under hog mode makes necessary. See MacAudioSinkFactory.
            services.AddSingleton<IAudioSinkFactory, MacAudioSinkFactory>();
        }
        else
        {
            services.AddSingleton<IAudioSinkFactory, SharedAudioSinkFactory>();
        }

        services.AddSingleton<AudioOutputCoordinator>();
        services.AddSingleton(sp => new GStreamerPcmBridgeFactory(
            sp.GetRequiredService<GStreamerRuntime>(),
            sp.GetRequiredService<GStreamerEqualiserController>(),
            sp.GetRequiredService<IMemoryMessageBus>(),
            sp.GetRequiredService<IAudioSinkFactory>(),
            sp.GetRequiredService<ILogger<GStreamerPcmBridge>>()));
        services.AddSingleton(sp =>
        {
            var output = sp.GetRequiredService<AudioOutputSettings>();
            // The bus starts at the default rate because nothing is playing yet — the first track moves it
            // to its own. Only the output pin comes from the settings.
            var bridge = sp.GetRequiredService<GStreamerPcmBridgeFactory>().Create(
                PcmFormat.DefaultBus,
                output.PinnedOutputRate(sp.GetRequiredService<IOutputDeviceRate>().CurrentSampleRate()),
                output.IsBitPerfect);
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

        services.AddSingleton<OutputVolumeController>();
        services.AddSingleton<IAudioPlayService, AudioPlayService>();
        services.AddSingleton<LoudnessGainCoordinator>();

        return services;
    }
}