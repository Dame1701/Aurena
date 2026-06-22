using System.Collections.Immutable;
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

    // These tests only assert the derived caption, so the actual band gains don't matter — a flat curve.
    private static readonly ImmutableArray<double> Flat = ImmutableArray.Create(new double[10]);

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

        _bus.Publish(new EqualizerGainsChangedEvent(Flat, "Auto: Rock + Jazz"));

        Assert.Equal("EQ: Rock + Jazz", vm.EqualizerLabel);
    }

    [Fact]
    public void PresetLabel_IsShownAsIs()
    {
        var vm = CreateViewModel();

        _bus.Publish(new EqualizerGainsChangedEvent(Flat, "Rock"));

        Assert.Equal("EQ: Rock", vm.EqualizerLabel);
    }

    [Fact]
    public void NullLabel_MeansCustomCurve()
    {
        var vm = CreateViewModel();

        _bus.Publish(new EqualizerGainsChangedEvent(Flat, null));

        Assert.Equal("EQ: Custom", vm.EqualizerLabel);
    }

    [Fact]
    public void OffLabel_ClearsTheCaption()
    {
        var vm = CreateViewModel();

        // First show something, then bypass.
        _bus.Publish(new EqualizerGainsChangedEvent(Flat, "Rock"));
        _bus.Publish(new EqualizerGainsChangedEvent(Flat, "Off"));

        Assert.True(string.IsNullOrEmpty(vm.EqualizerLabel));
    }
}