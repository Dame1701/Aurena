// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio;
using Aurena.Audio.Playback;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Models;
using Aurena.UI.Common;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Aurena.Tests.Audio;

// What the strip shows about the output before anything has changed.
//
// The audio services are activated before the main window is built, so the announcement that describes the
// mode at startup is made to a bus nobody is listening on yet. An identical announcement is then dropped on
// purpose — that guard closes a feedback loop with the Output editor's rate picker — so the strip could
// never catch up: it stayed silent about bit-perfect output, through a whole track, until the mode was
// switched off and on again by hand.
public sealed class OutputAnnouncementOnStartupTests
{
    private readonly SyncBus _bus = new();
    private readonly FakeOutputControl _output = new();

    private AudioOutputCoordinator CreateCoordinator(
        AudioOutputSettings settings, FakeOutputDeviceVolume? volume = null)
    {
        _output.OutputFormat = PcmFormat.StereoFloat(44100);
        return new AudioOutputCoordinator(
            _bus, _output, settings, new FakeOutputDeviceRate(44100),
            volume ?? new FakeOutputDeviceVolume(), NullLogger<AudioOutputCoordinator>.Instance);
    }

    private static AudioOutputSettings BitPerfect()
        => new() { OutputRate = AudioOutputSettings.BitPerfect, TakesExclusiveControl = true };

    private SignalChainViewModel CreateStrip(AudioOutputSettings settings)
        => new(_bus, new ImmediateDispatcher(), settings, new FakeOutputDeviceRate(44100),
            new AudioProcessingAvailability(_bus, new ImmediateDispatcher(), settings));

    [Fact]
    public void AStripBuiltAfterTheOutputSettled_StillNamesTheMode()
    {
        // The real order: audio up first, window second. Nothing changes between them, so without the
        // strip asking for itself there is no second announcement for it to hear.
        var settings = BitPerfect();
        using var _ = CreateCoordinator(settings);

        var strip = CreateStrip(settings);

        Assert.True(strip.HasBitPerfect, "the strip says nothing about a mode that is switched on");
    }

    [Fact]
    public void AFaderBuiltAfterTheOutputSettled_KnowsItHasNothingToMove()
    {
        // The same staleness one control along, and this one is worse than a missing word: the fader was
        // live and answered to nothing, because bit-perfect had taken Aurena's own volume out of the chain
        // and the device — a fixed output — had none of its own to hand it.
        var settings = BitPerfect();
        using var _ = CreateCoordinator(settings, new FakeOutputDeviceVolume(hasControl: false));

        var transport = CreateTransport(settings);

        Assert.False(transport.CanSetVolume, "the fader is live with no volume behind it");
    }

    private PlayerTransportViewModel CreateTransport(AudioOutputSettings settings)
    {
        var audio = Substitute.For<IAudioPlayService>();
        audio.State.Returns(PlayerState.NoMedia);
        return new PlayerTransportViewModel(
            _bus, audio, new ImmediateDispatcher(),
            new CrossfadeSettings(),
            new ThemeSettings(),
            new VuMeterViewModel(_bus, new ImmediateDispatcher(), new VuMeterSettings()),
            new PlaybackWarningViewModel(_bus, new ImmediateDispatcher()),
            new PlayQueueViewModel(_bus, new PlayQueueService(_bus), new ImmediateDispatcher()),
            CreateStrip(settings));
    }
}
