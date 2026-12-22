// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Testing;
using NSubstitute;

namespace Kiosk.Plugin.Tests;

// The kiosk audio menu must hand the PCM bridge the active sink so it routes there explicitly (pipewire
// won't default-route to a no-ELD HDMI sink). Desktop must NOT — its bridge stays on autoaudiosink.
public class AudioOutputViewModelTests
{
    private static IAudioOutputService AudioServiceWithDefault(string sinkId)
    {
        var audio = Substitute.For<IAudioOutputService>();
        audio.GetOutputsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<AudioOutput>>(
                [new AudioOutput(sinkId, "HDMI", true, AudioOutputKind.Hdmi)]));
        return audio;
    }

    private static AudioOutputViewModel CreateViewModel(SyncBus bus, bool isKiosk)
        => new(
            AudioServiceWithDefault("sink.hdmi"),
            Substitute.For<IBluetoothService>(),
            bus,
            new AppEnvironment(isKiosk, false));

    [Fact]
    public async Task RefreshAsync_InKiosk_PublishesActiveSinkToBridge()
    {
        // Arrange
        var bus = new SyncBus();
        var vm = CreateViewModel(bus, true);

        // Act
        await vm.RefreshAsync();

        // Assert
        Assert.Contains(bus.Published, e => e is AudioOutputDeviceChangedEvent { SinkName: "sink.hdmi" });
    }

    [Fact]
    public async Task RefreshAsync_NotKiosk_DoesNotPublish()
    {
        // Arrange
        var bus = new SyncBus();
        var vm = CreateViewModel(bus, false);

        // Act
        await vm.RefreshAsync();

        // Assert
        Assert.DoesNotContain(bus.Published, e => e is AudioOutputDeviceChangedEvent);
    }
}