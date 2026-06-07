using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Audora.Appliance;
using Audora.Core.Events;
using NSubstitute;

namespace Audora.Tests.Appliance;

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
    {
        return new AudioOutputViewModel(
            AudioServiceWithDefault("sink.hdmi"),
            Substitute.For<IBluetoothService>(),
            bus,
            new AppEnvironment(isKiosk));
    }

    [Fact]
    public async Task RefreshAsync_InKiosk_PublishesActiveSinkToBridge()
    {
        // Arrange
        var bus = new SyncBus();
        var vm = CreateViewModel(bus, isKiosk: true);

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
        var vm = CreateViewModel(bus, isKiosk: false);

        // Act
        await vm.RefreshAsync();

        // Assert
        Assert.DoesNotContain(bus.Published, e => e is AudioOutputDeviceChangedEvent);
    }
}
