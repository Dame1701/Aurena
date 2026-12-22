// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio;
using static Aurena.Audio.MacCoreAudio;

namespace Aurena.Tests.Audio;

// Choosing which physical format to put the output stream in. This is the arithmetic behind the last
// unkept part of bit-perfect output on macOS: holding the device stops anything else mixing into it, but a
// device left configured at 16 bits still narrows a 24-bit file on its way to the converter, and nothing in
// the chain above can see it happen.
//
// The rule the whole thing turns on: never choose a format narrower than the file. Everything else here is
// tie-breaking.
public sealed class CoreAudioPhysicalFormatTests
{
    [Fact]
    public void TheNarrowestFormatThatCarriesEveryBitIsChosen()
    {
        // A DAC offering the usual three widths, and a 24-bit file. 32 would carry it losslessly too, but
        // 24 is what the file is: asking the hardware for more than the file has is a conversion nobody
        // asked for, in the one mode that exists to avoid them.
        var offered = new[] { Pcm(96000, 16), Pcm(96000, 24), Pcm(96000, 32) };

        var chosen = CoreAudioPhysicalFormats.Best(offered, 96000, significantBits: 24, channels: 2);

        Assert.Equal(24u, chosen!.Value.BitsPerChannel);
    }

    [Fact]
    public void AFormatNarrowerThanTheFileIsNeverChosen()
    {
        // The bug this exists to stop. 16 is the nearest width to the file and the narrowest on offer, and
        // choosing it would throw away eight bits of every sample — silently, because the chain above has
        // already handed the samples over intact and has no way to learn what the hardware did with them.
        var offered = new[] { Pcm(96000, 16), Pcm(96000, 32) };

        var chosen = CoreAudioPhysicalFormats.Best(offered, 96000, significantBits: 24, channels: 2);

        Assert.Equal(32u, chosen!.Value.BitsPerChannel);
    }

    [Fact]
    public void WhenNothingIsWideEnough_TheWidestOnOfferIsChosen()
    {
        // A 16-bit-only device and a 24-bit file. The mode cannot be kept, and the honest answer is to get
        // as close as the hardware allows and let the readout say it fell short — refusing to play, or
        // leaving the device on something narrower still, helps nobody.
        var offered = new[] { Pcm(44100, 8), Pcm(44100, 16) };

        var chosen = CoreAudioPhysicalFormats.Best(offered, 44100, significantBits: 24, channels: 2);

        Assert.Equal(16u, chosen!.Value.BitsPerChannel);
    }

    [Fact]
    public void FormatsAtAnotherRateAreIgnored()
    {
        // The rate has already been settled by the time this is asked; a format is only a candidate if it
        // keeps the device there. A wider format at the wrong rate would buy width and lose the rate,
        // which is the worse half of the same trade.
        var offered = new[] { Pcm(44100, 32), Pcm(96000, 24) };

        var chosen = CoreAudioPhysicalFormats.Best(offered, 96000, significantBits: 24, channels: 2);

        Assert.Equal(24u, chosen!.Value.BitsPerChannel);
        Assert.Equal(96000d, chosen.Value.SampleRate);
    }

    [Fact]
    public void ARangedRateCountsWhenTheTargetFallsInsideIt()
    {
        // A USB interface with an adjustable clock reports a span rather than a rate — the same shape
        // CoreAudioRates already handles for the nominal rate, and for the same reason.
        var offered = new[] { Ranged(Asbd(0, 24), 44100, 192000) };

        var chosen = CoreAudioPhysicalFormats.Best(offered, 96000, significantBits: 24, channels: 2);

        Assert.Equal(24u, chosen!.Value.BitsPerChannel);
    }

    [Fact]
    public void TheChosenFormatCarriesTheRateItWasChosenFor()
    {
        // What is written back has to name the rate: a candidate drawn from a range carries no rate of its
        // own, and writing it as it came would leave the device to pick one.
        var offered = new[] { Ranged(Asbd(0, 24), 44100, 192000) };

        var chosen = CoreAudioPhysicalFormats.Best(offered, 88200, significantBits: 24, channels: 2);

        Assert.Equal(88200d, chosen!.Value.SampleRate);
    }

    [Fact]
    public void FormatsThatAreNotLinearPcmAreIgnored()
    {
        // An HDMI or optical output advertises encoded formats it can pass through. They are not something
        // to put a decoded stream into, whatever width they claim.
        var offered = new[] { Ranged(Asbd(48000, 24, formatId: 0x61632D33), 48000, 48000), Pcm(48000, 16) };

        var chosen = CoreAudioPhysicalFormats.Best(offered, 48000, significantBits: 16, channels: 2);

        Assert.Equal(16u, chosen!.Value.BitsPerChannel);
    }

    [Fact]
    public void FormatsWithADifferentChannelCountAreIgnored()
    {
        // The device's channel layout is not ours to reconfigure — we are choosing a width, not rewiring
        // a multichannel interface — so only the formats matching what it already carries are candidates.
        var offered = new[] { Pcm(48000, 32, channels: 8), Pcm(48000, 24, channels: 2) };

        var chosen = CoreAudioPhysicalFormats.Best(offered, 48000, significantBits: 24, channels: 2);

        Assert.Equal(2u, chosen!.Value.ChannelsPerFrame);
        Assert.Equal(24u, chosen.Value.BitsPerChannel);
    }

    [Fact]
    public void AtTheSameWidth_IntegerIsPreferredToFloat()
    {
        // Converters take integers. A float physical format of the same width means the HAL converting on
        // the way out, which is exactly the stage this mode exists to remove.
        var offered = new[] { Float(48000, 32), Pcm(48000, 32) };

        var chosen = CoreAudioPhysicalFormats.Best(offered, 48000, significantBits: 32, channels: 2);

        Assert.True((chosen!.Value.FormatFlags & FormatFlagIsSignedInteger) != 0);
    }

    [Fact]
    public void ADeviceThatOffersNothingUsableIsLeftAlone()
    {
        // Nothing to choose is not the same as choosing badly. Null means "do not write", which leaves the
        // device exactly as its owner had it.
        Assert.Null(CoreAudioPhysicalFormats.Best([], 48000, significantBits: 24, channels: 2));
        Assert.Null(CoreAudioPhysicalFormats.Best([Pcm(44100, 24)], 96000, significantBits: 24, channels: 2));
    }

    [Fact]
    public void AFloatFormatCarriesOnlyItsMantissa()
    {
        // The probe that found this: a built-in Mac output offers nothing but 32-bit float. Counting that
        // as thirty-two bits would call it wide enough for a 32-bit integer file, and it is not — a float
        // holds integers exactly only up to its mantissa, which is twenty-four bits of a 32-bit float.
        Assert.Equal(24, CoreAudioPhysicalFormats.CarryingBits(Asbd(44100, 32, flags: FormatFlagIsFloat)));
        Assert.Equal(53, CoreAudioPhysicalFormats.CarryingBits(Asbd(44100, 64, flags: FormatFlagIsFloat)));
    }

    [Fact]
    public void AnIntegerFormatCarriesEveryBitItClaims()
    {
        Assert.Equal(24, CoreAudioPhysicalFormats.CarryingBits(Asbd(44100, 24)));
        Assert.Equal(16, CoreAudioPhysicalFormats.CarryingBits(Asbd(44100, 16)));
    }

    // A degenerate range, which is how nearly every device reports a format it offers at one fixed rate.
    private static AudioStreamRangedDescription Pcm(int sampleRate, uint bits, uint channels = 2)
        => Ranged(Asbd(sampleRate, bits, channels), sampleRate, sampleRate);

    private static AudioStreamRangedDescription Float(int sampleRate, uint bits, uint channels = 2)
        => Ranged(
            Asbd(sampleRate, bits, channels, FormatFlagIsFloat | FormatFlagIsPacked),
            sampleRate, sampleRate);

    private static AudioStreamBasicDescription Asbd(
        int sampleRate,
        uint bits,
        uint channels = 2,
        uint flags = FormatFlagIsSignedInteger | FormatFlagIsPacked,
        uint formatId = LinearPcm)
        => new()
        {
            SampleRate = sampleRate,
            FormatId = formatId,
            FormatFlags = flags,
            ChannelsPerFrame = channels,
            BitsPerChannel = bits,
            BytesPerFrame = bits / 8 * channels,
            FramesPerPacket = 1,
            BytesPerPacket = bits / 8 * channels
        };

    private static AudioStreamRangedDescription Ranged(
        AudioStreamBasicDescription format, double minimum, double maximum)
        => new() { Format = format, MinimumSampleRate = minimum, MaximumSampleRate = maximum };
}
