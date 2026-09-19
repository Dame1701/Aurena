// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Audio.Playback;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.UI.Common;
using NSubstitute;

namespace Aurena.Tests.UI;

// The VU meter's bar width is a persisted appearance setting edited from the Themes editor. It applies
// live rather than on relaunch, so the transport picks the change up off the bus; and because the meter
// derives its bar count from its own width, the setting is a width per bar rather than a bar count.
public sealed class VuBarPitchSettingTests
{
    private readonly IAudioPlayService _audio = Substitute.For<IAudioPlayService>();
    private readonly SyncBus _bus = new();

    [Fact]
    public void TheTransport_StartsAtThePersistedWidth()
    {
        var vm = CreateTransport(new ThemeSettings { VuBarPitch = 9 });

        Assert.Equal(9, vm.VuBarPitch);
    }

    [Fact]
    public void TheTransport_FallsBackToTheDefaultWhenNothingIsPersisted()
    {
        var vm = CreateTransport(new ThemeSettings());

        Assert.Equal(ThemeSettings.DefaultVuBarPitch, vm.VuBarPitch);
    }

    [Fact]
    public void ChangingTheSetting_ReachesTheTransportWithoutARelaunch()
    {
        var vm = CreateTransport(new ThemeSettings());

        _bus.Publish(new VuBarPitchChangedEvent(8));

        Assert.Equal(8, vm.VuBarPitch);
    }

    [Fact]
    public void ClearingTheSetting_RestoresTheDefaultWidth()
    {
        var vm = CreateTransport(new ThemeSettings { VuBarPitch = 8 });

        _bus.Publish(new VuBarPitchChangedEvent(null));

        Assert.Equal(ThemeSettings.DefaultVuBarPitch, vm.VuBarPitch);
    }

    [Theory]
    [InlineData(1, ThemeSettings.MinVuBarPitch)]
    [InlineData(999, ThemeSettings.MaxVuBarPitch)]
    public void AWidthFromOutsideTheRange_IsClamped(double persisted, double expected)
    {
        // A hand-edited appsettings.json is the realistic source: a pitch of 1 would ask for thousands of
        // sub-pixel bars, and an enormous one would leave a single block.
        var vm = CreateTransport(new ThemeSettings { VuBarPitch = persisted });

        Assert.Equal(expected, vm.VuBarPitch);
    }

    [Fact]
    public void TheEditedWidth_DrivesTheBarCountTheMeterDraws()
    {
        // The setting's whole purpose: a narrower bar is more bars across the same meter.
        var wide = VuBarsControl.ComputeBarCount(1200, ThemeSettings.MaxVuBarPitch);
        var narrow = VuBarsControl.ComputeBarCount(1200, ThemeSettings.MinVuBarPitch);

        Assert.True(narrow > wide, $"narrower bars should mean more of them (narrow {narrow}, wide {wide})");
    }

    private PlayerTransportViewModel CreateTransport(ThemeSettings themeSettings)
        => new(
            _bus, _audio, new ImmediateDispatcher(),
            new CrossfadeSettings(),
            themeSettings,
            new VuMeterViewModel(_bus, new ImmediateDispatcher(), new VuMeterSettings()),
            new PlaybackWarningViewModel(_bus, new ImmediateDispatcher()),
            new PlayQueueViewModel(_bus, new PlayQueueService(_bus), new ImmediateDispatcher()),
            new SignalChainViewModel(_bus, new ImmediateDispatcher(), new AudioOutputSettings(),
                new FakeOutputDeviceRate(), new AudioProcessingAvailability(_bus, new ImmediateDispatcher(), new AudioOutputSettings())),
            new AudioProcessingAvailability(_bus, new ImmediateDispatcher(), new AudioOutputSettings()));
}
