using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.UI.Common;
using NSubstitute;

namespace Aurena.Tests.UI;

// The transport shows a compact "now-applying" EQ caption that follows the same gains event the settings
// panel uses. These tests assert the caption it derives for each kind of source label and that it clears
// when the EQ is bypassed.
public sealed class PlayerTransportEqualizerLabelTests
{
    private readonly SyncBus _bus = new();

    private PlayerTransportViewModel CreateViewModel()
    {
        var audio = Substitute.For<IAudioPlayService>();
        audio.State.Returns(PlayerState.NoMedia);
        return new PlayerTransportViewModel(
            _bus, audio, new ImmediateDispatcher(),
            new CrossfadeSettings(), new RemoteApiSettings(),
            new VuMeterViewModel(_bus, new ImmediateDispatcher(), new VuMeterSettings()),
            new PlaybackWarningViewModel(_bus, new ImmediateDispatcher()));
    }

    [Fact]
    public void AutoLabel_IsShownWithoutTheAutoPrefix()
    {
        var vm = CreateViewModel();

        _bus.Publish(new EqualizerGainsChangedEvent(new double[10], "Auto: Rock + Jazz"));

        Assert.Equal("EQ: Rock + Jazz", vm.EqualizerLabel);
    }

    [Fact]
    public void PresetLabel_IsShownAsIs()
    {
        var vm = CreateViewModel();

        _bus.Publish(new EqualizerGainsChangedEvent(new double[10], "Rock"));

        Assert.Equal("EQ: Rock", vm.EqualizerLabel);
    }

    [Fact]
    public void NullLabel_MeansCustomCurve()
    {
        var vm = CreateViewModel();

        _bus.Publish(new EqualizerGainsChangedEvent(new double[10], null));

        Assert.Equal("EQ: Custom", vm.EqualizerLabel);
    }

    [Fact]
    public void OffLabel_ClearsTheCaption()
    {
        var vm = CreateViewModel();

        // First show something, then bypass.
        _bus.Publish(new EqualizerGainsChangedEvent(new double[10], "Rock"));
        _bus.Publish(new EqualizerGainsChangedEvent(new double[10], "Off"));

        Assert.True(string.IsNullOrEmpty(vm.EqualizerLabel));
    }
}