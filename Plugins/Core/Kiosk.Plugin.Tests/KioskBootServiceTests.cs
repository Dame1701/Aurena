// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.Services;
using Aurena.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Kiosk.Plugin.Tests;

// On a kiosk boot the service re-applies the saved display resolution and points the PCM bridge at the
// active sink (pipewire won't default-route to a no-ELD HDMI sink). On a desktop launch it does neither.
public class KioskBootServiceTests
{
    private static KioskBootService Create(
        SyncBus bus, IDisplayService display, IAudioOutputService audio, bool isKiosk)
        => new(
            new AppEnvironment(isKiosk, false),
            display,
            audio,
            bus,
            Substitute.For<IMediaPlayerEngine>(),
            NullLogger<KioskBootService>.Instance);

    private static IAudioOutputService AudioServiceWithDefault(string sinkId)
    {
        var audio = Substitute.For<IAudioOutputService>();
        audio.GetOutputsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<AudioOutput>>(
                [new AudioOutput(sinkId, "HDMI", true, AudioOutputKind.Hdmi)]));
        return audio;
    }

    [Fact]
    public async Task StartAsync_InKiosk_AppliesResolutionAndPublishesActiveSink()
    {
        var bus = new SyncBus();
        var display = Substitute.For<IDisplayService>();
        var service = Create(bus, display, AudioServiceWithDefault("sink.hdmi"), true);

        await service.StartAsync(CancellationToken.None);

        display.Received(1).ApplyPersisted();
        Assert.Contains(bus.Published, e => e is AudioOutputDeviceChangedEvent { SinkName: "sink.hdmi" });
    }

    [Fact]
    public async Task StartAsync_NotKiosk_DoesNothing()
    {
        var bus = new SyncBus();
        var display = Substitute.For<IDisplayService>();
        var service = Create(bus, display, AudioServiceWithDefault("sink.hdmi"), false);

        await service.StartAsync(CancellationToken.None);

        display.DidNotReceive().ApplyPersisted();
        Assert.DoesNotContain(bus.Published, e => e is AudioOutputDeviceChangedEvent);
    }
}