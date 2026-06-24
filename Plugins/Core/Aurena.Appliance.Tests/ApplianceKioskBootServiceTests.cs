using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.Services;
using Aurena.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Aurena.Appliance.Tests;

// On a kiosk boot the service re-applies the saved display resolution and points the PCM bridge at the
// active sink (pipewire won't default-route to a no-ELD HDMI sink). On a desktop launch it does neither.
public class ApplianceKioskBootServiceTests
{
    private static ApplianceKioskBootService Create(
        SyncBus bus, IDisplayService display, IAudioOutputService audio, bool isKiosk)
    {
        return new ApplianceKioskBootService(
            new AppEnvironment(isKiosk, isTestMode: false),
            display,
            audio,
            bus,
            Substitute.For<IMediaPlayerEngine>(),
            NullLogger<ApplianceKioskBootService>.Instance);
    }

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
        var service = Create(bus, display, AudioServiceWithDefault("sink.hdmi"), isKiosk: true);

        await service.StartAsync(CancellationToken.None);

        display.Received(1).ApplyPersisted();
        Assert.Contains(bus.Published, e => e is AudioOutputDeviceChangedEvent { SinkName: "sink.hdmi" });
    }

    [Fact]
    public async Task StartAsync_NotKiosk_DoesNothing()
    {
        var bus = new SyncBus();
        var display = Substitute.For<IDisplayService>();
        var service = Create(bus, display, AudioServiceWithDefault("sink.hdmi"), isKiosk: false);

        await service.StartAsync(CancellationToken.None);

        display.DidNotReceive().ApplyPersisted();
        Assert.DoesNotContain(bus.Published, e => e is AudioOutputDeviceChangedEvent);
    }
}
