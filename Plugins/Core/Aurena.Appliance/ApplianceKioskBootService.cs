// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Services;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Aurena.Appliance;

// One-time kiosk boot setup, run only when Aurena launches as the Pi appliance:
//
//  1. Re-apply the saved display resolution. Persisted as a tier in the data dir and re-applied here so
//     it survives reboots regardless of whether KWin's own config daemon is running on the minimal kiosk
//     session. (A non-native tier briefly resizes the already-shown splash; native kiosks are unaffected.)
//
//  2. Point the audio engine's PCM bridge at the saved sink. aurena-run has already set the default sink,
//     but the bridge must be born routing there explicitly — pipewire won't default-route to an
//     unavailable (no-ELD) HDMI sink.
//
// Depends on IMediaPlayerEngine purely for ordering: the engine subscribes to AudioOutputDeviceChangedEvent
// in its constructor, so taking it as a dependency guarantees it is constructed — and thus subscribed —
// before StartAsync publishes (all hosted services are instantiated before any are started).
internal sealed class ApplianceKioskBootService(
    AppEnvironment environment,
    IDisplayService displayService,
    IAudioOutputService audioOutputService,
    IMemoryMessageBus messageBus,
    IMediaPlayerEngine engine,
    ILogger<ApplianceKioskBootService> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        _ = engine;

        if (!environment.IsKiosk)
        {
            return;
        }

        displayService.ApplyPersisted();

        try
        {
            var outputs = await audioOutputService.GetOutputsAsync();
            if (outputs.FirstOrDefault(o => o.IsDefault) is { } active)
            {
                messageBus.Publish(new AudioOutputDeviceChangedEvent(active.Id));
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to sync initial audio output to the bridge");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
