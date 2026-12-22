// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio;
using Aurena.Audio.Pcm;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Tests.Audio;

// The device's width, which is the other half of the question its rate answers. Matching the rate stops the
// hardware resampling; matching the width stops it truncating — and a device sitting at 16 bits narrows a
// 24-bit file just as thoroughly as a wrong rate resamples it, with nothing in the chain above able to see
// it happen.
//
// These are about what the coordinator asks for and what it is then willing to claim. Which format the
// platform picks to satisfy it is CoreAudioPhysicalFormatTests.
public sealed class DeviceSampleWidthTests
{
    private readonly SyncBus _bus = new();
    private readonly FakeOutputControl _output = new();

    [Fact]
    public void InBitPerfect_TheDeviceIsAskedToCarryTheFilesOwnWidth()
    {
        // A 24-bit file into a device configured at 16. Holding the device stops everything else mixing
        // into it and leaves this untouched, which is the gap: the promise is about the samples, and this
        // is the last stage that can still alter one.
        var device = new FakeOutputDeviceRate(44100) { Width = 16 };
        _ = CreateCoordinator(BitPerfect(), device, PcmSampleFormat.S24_32Le);

        PlayATrack();

        Assert.Contains(24, device.WidthRequested);
        Assert.Equal(24, device.Width);
    }

    [Fact]
    public void NotInBitPerfect_TheDevicesWidthIsLeftAlone()
    {
        // The device's format is machine-wide state, and a mode that converts anyway gains nothing by
        // reconfiguring it. Only the mode that promises not to alter samples has a reason to ask.
        var device = new FakeOutputDeviceRate(44100) { Width = 16 };
        _ = CreateCoordinator(Settings(96000), device, PcmSampleFormat.S24_32Le, outputRate: 96000);

        PlayATrack();

        Assert.Empty(device.WidthRequested);
        Assert.Equal(16, device.Width);
    }

    [Fact]
    public void ADeviceNarrowerThanTheFile_IsNotCalledBitPerfect()
    {
        // The rate matches and the device is held, so every earlier stage of the claim holds — and the
        // samples are still being cut down to sixteen bits on their way to the converter. Reporting
        // "bit-perfect" here is the one thing this mode must never do.
        var device = new FakeOutputDeviceRate(44100) { Width = 16, MaximumWidth = 16 };

        var reported = Announce(BitPerfect(), device, PcmSampleFormat.S24_32Le);

        Assert.Equal(BitPerfectState.SystemConverting, reported?.BitPerfect);
    }

    [Fact]
    public void ADeviceAsWideAsTheFile_IsCalledBitPerfect()
    {
        var device = new FakeOutputDeviceRate(44100) { Width = 16 };

        var reported = Announce(BitPerfect(), device, PcmSampleFormat.S24_32Le);

        Assert.Equal(24, device.Width);
        Assert.Equal(BitPerfectState.BitPerfect, reported?.BitPerfect);
    }

    [Fact]
    public void ADeviceWiderThanTheFile_IsStillBitPerfect()
    {
        // A converter that only runs at 32 bits, carrying a 24-bit file. Padding is exact — every bit of
        // the file arrives — so this is a wider container, not a conversion, and the claim survives it.
        var device = new FakeOutputDeviceRate(44100) { Width = 32, MinimumWidth = 32 };

        var reported = Announce(BitPerfect(), device, PcmSampleFormat.S24_32Le);

        Assert.Equal(32, device.Width);
        Assert.Equal(BitPerfectState.BitPerfect, reported?.BitPerfect);
    }

    [Fact]
    public void ADeviceThatCannotSayItsWidth_IsNotHeldAgainstIt()
    {
        // Every platform but macOS, today. An unanswerable question is not a failed one: the rate and the
        // hold are still known, and downgrading on the strength of something never measured would make
        // the readout wrong in the other direction.
        var device = new FakeOutputDeviceRate(44100);

        var reported = Announce(BitPerfect(), device, PcmSampleFormat.S24_32Le);

        Assert.Equal(0, device.Width);
        Assert.Equal(BitPerfectState.BitPerfect, reported?.BitPerfect);
    }

    [Fact]
    public void AFloatFile_IsNeverReportedAsNarrowed()
    {
        // A decoded lossy stream arrives as float and has no quantised width to preserve — there is no
        // "every bit of the file" to lose. Comparing its nominal 32 against a device carrying 24 would
        // report every mp3 played in this mode as being cut down, which is the over-claiming this guards
        // against, pointed the other way.
        var device = new FakeOutputDeviceRate(44100) { Width = 24, MaximumWidth = 24 };

        var reported = Announce(BitPerfect(), device, PcmSampleFormat.F32Le);

        Assert.Equal(BitPerfectState.BitPerfect, reported?.BitPerfect);
    }

    private AudioOutputFormatChangedEvent? Announce(
        AudioOutputSettings settings, FakeOutputDeviceRate device, PcmSampleFormat sampleFormat)
    {
        AudioOutputFormatChangedEvent? reported = null;
        _bus.Subscribe<AudioOutputFormatChangedEvent>(e => reported = e);

        _ = CreateCoordinator(settings, device, sampleFormat);
        PlayATrack();

        return reported;
    }

    private AudioOutputCoordinator CreateCoordinator(
        AudioOutputSettings settings,
        FakeOutputDeviceRate device,
        PcmSampleFormat sampleFormat,
        int outputRate = 44100)
    {
        // Bit-perfect pins nothing, so what the device is fed is what the bus carries — the file's own
        // rate, channels and width.
        _output.BusFormat = new PcmFormat(44100, 2, sampleFormat);
        _output.OutputFormat = PcmFormat.StereoFloat(outputRate);
        return new AudioOutputCoordinator(
            _bus, _output, settings, device, new FakeOutputDeviceVolume(),
            NullLogger<AudioOutputCoordinator>.Instance);
    }

    private static AudioOutputSettings BitPerfect()
        => Settings(AudioOutputSettings.BitPerfect, takesExclusiveControl: true);

    private static AudioOutputSettings Settings(int outputRate, bool takesExclusiveControl = false)
        => new()
        {
            OutputRate = outputRate,
            TakesExclusiveControl = takesExclusiveControl
        };

    private void PlayATrack()
        => _bus.PublishTrackChange(new TrackCollection { OrderedTracks = [new FakeTrack()] }, 0);
}
