// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;

namespace Aurena.Tests.Core;

// PcmFormat is the description every byte calculation on the audio path derives from, and the thing the
// bridge compares to decide whether a provider's audio can flow. These pin the two properties the rest of
// the path leans on: that the derived sizes match the encoding, and that an un-negotiated format is
// recognisable as one rather than looking like a usable 0 Hz stream.
public class PcmFormatTests
{
    [Theory]
    [InlineData(PcmSampleFormat.S16Le, 2)]
    [InlineData(PcmSampleFormat.S32Le, 4)]
    [InlineData(PcmSampleFormat.F32Le, 4)]
    public void BytesPerSample_MatchesTheEncodingWidth(PcmSampleFormat sampleFormat, int expected)
    {
        // Act
        var format = new PcmFormat(44100, 2, sampleFormat);

        // Assert
        Assert.Equal(expected, format.BytesPerSample);
        Assert.Equal(expected * 2, format.BytesPerFrame);
        Assert.Equal(expected * 2 * 44100, format.BytesPerSecond);
    }

    [Fact]
    public void IsValid_IsFalseForAnUnnegotiatedFormat()
    {
        // A decoder reports zeroes until it prerolls. The bridge waits on this rather than reconfiguring
        // the pipeline to a 0 Hz bus, which would divide by zero when stamping the timeline.
        Assert.False(default(PcmFormat).IsValid);
        Assert.False(new PcmFormat(0, 2, PcmSampleFormat.F32Le).IsValid);
        Assert.False(new PcmFormat(44100, 0, PcmSampleFormat.F32Le).IsValid);
        Assert.True(new PcmFormat(44100, 2, PcmSampleFormat.F32Le).IsValid);
    }

    [Fact]
    public void ToCaps_RoundTripsThroughTheGStreamerFormatToken()
    {
        // Act
        var caps = PcmFormat.StereoFloat(96000).ToCaps();

        // Assert
        Assert.Equal("audio/x-raw,format=F32LE,rate=96000,channels=2,layout=interleaved", caps);
        Assert.Equal(PcmSampleFormat.F32Le, PcmSampleFormatExtensions.FromGStreamerFormat("F32LE"));
    }

    [Fact]
    public void FromGStreamerFormat_UnknownToken_IsNull()
    {
        // An encoding the PCM path cannot carry must read back as "unknown" so the album provider ignores
        // the negotiation rather than describing the stream wrongly. Unsigned and big-endian are the real
        // examples now that bit-perfect output has widened the signed little-endian set: silence is zero
        // for every format the bus carries, and for U8 it is 128.
        Assert.Null(PcmSampleFormatExtensions.FromGStreamerFormat("U8"));
        Assert.Null(PcmSampleFormatExtensions.FromGStreamerFormat("F32BE"));
        Assert.Null(PcmSampleFormatExtensions.FromGStreamerFormat(null));
    }

    [Fact]
    public void DefaultBus_IsStereoFloatAtCdRate()
    {
        // Act
        var bus = PcmFormat.DefaultBus;

        // Assert
        Assert.Equal(new PcmFormat(44100, 2, PcmSampleFormat.F32Le), bus);
    }
}
