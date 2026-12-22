// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio.Playback;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.Models;
using Aurena.UI.Common;
using NSubstitute;

namespace Aurena.Tests.UI;

// Whose volume the fader is on, and what it calls itself while it is on each. The interesting one is the
// state where there is no volume to move at all: bit-perfect output has withdrawn Aurena's own, and the
// device is a fixed output with none of its own. The fader is dead there, and the whole question is
// whether a listener can see why without hovering a greyed-out control.
public sealed class PlayerTransportVolumeSourceTests
{
    private readonly IAudioPlayService _audio = Substitute.For<IAudioPlayService>();
    private readonly SyncBus _bus = new();

    private PlayerTransportViewModel CreateViewModel()
    {
        _audio.State.Returns(PlayerState.NoMedia);
        return new PlayerTransportViewModel(
            _bus, _audio, new ImmediateDispatcher(),
            new CrossfadeSettings(),
            new ThemeSettings(),
            new VuMeterViewModel(_bus, new ImmediateDispatcher(), new VuMeterSettings()),
            new PlaybackWarningViewModel(_bus, new ImmediateDispatcher()),
            new PlayQueueViewModel(_bus, new PlayQueueService(_bus), new ImmediateDispatcher()),
            new SignalChainViewModel(_bus, new ImmediateDispatcher(), new AudioOutputSettings(),
                new FakeOutputDeviceRate(),
                new AudioProcessingAvailability(_bus, new ImmediateDispatcher(), new AudioOutputSettings())));
    }

    private void Announce(AudioVolumeSource source)
        => _bus.Publish(new AudioOutputFormatChangedEvent(
            PcmFormat.StereoFloat(44100), PcmFormat.StereoFloat(44100), 44100, false,
            BitPerfectState.BitPerfect, source));

    [Fact]
    public void TheDeadFaderSaysSoInItsTitle()
    {
        // The reason lives in the tooltip, and a greyed-out slider is the one control nobody hovers. The
        // title is the only part read at a glance, so it has to carry that there is nothing here to move.
        var vm = CreateViewModel();

        Announce(AudioVolumeSource.None);

        Assert.False(vm.CanSetVolume);
        Assert.NotEqual("Volume", vm.VolumeTitle);
    }

    [Fact]
    public void EachSourceTitlesTheFaderDifferently()
    {
        // Three states, three names: Aurena's own level, the device's, and no level at all. A title shared
        // between two of them would be the fader changing hands in silence.
        var vm = CreateViewModel();

        Announce(AudioVolumeSource.App);
        var app = vm.VolumeTitle;

        Announce(AudioVolumeSource.Device);
        var device = vm.VolumeTitle;

        Announce(AudioVolumeSource.None);

        Assert.NotEqual(app, device);
        Assert.NotEqual(device, vm.VolumeTitle);
        Assert.NotEqual(app, vm.VolumeTitle);
    }
}
