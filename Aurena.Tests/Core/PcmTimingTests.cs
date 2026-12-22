// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;

namespace Aurena.Tests.Core;

public class PcmTimingTests
{
    private const int SampleRate = 44100;
    private const int Stereo = 2;

    private static readonly PcmFormat CdS16 = new(SampleRate, Stereo, PcmSampleFormat.S16Le);
    private static readonly PcmFormat CdFloat = new(SampleRate, Stereo, PcmSampleFormat.F32Le);

    [Fact]
    public void BytesForTime_OneSecondStereo_IsSampleRateTimesFrameSize()
    {
        // Act
        var bytes = PcmTiming.BytesForTime(TimeSpan.FromSeconds(1), CdS16);

        // Assert
        Assert.Equal(44100 * 2 * 2, bytes);
    }

    [Fact]
    public void BytesForTime_Mono_HalfOfStereo()
    {
        // Act
        var mono = PcmTiming.BytesForTime(TimeSpan.FromSeconds(1), CdS16 with { ChannelCount = 1 });
        var stereo = PcmTiming.BytesForTime(TimeSpan.FromSeconds(1), CdS16);

        // Assert
        Assert.Equal(stereo / 2, mono);
    }

    // The regression the parameterised ruler exists to prevent. Position and seek targets in the retro
    // engine are derived from a byte count, and the same count means two different durations depending on
    // how wide its samples are — a float block holds half the audio an S16 block of the same size does.
    // Before the format was part of the conversion this was an unchecked assumption of 16-bit, so widening
    // the bus would have halved every reported position and sent every seek to the wrong place.
    [Fact]
    public void BytesForTime_FloatFormat_IsTwiceTheBytesOfS16ForTheSameDuration()
    {
        // Act
        var asS16 = PcmTiming.BytesForTime(TimeSpan.FromSeconds(1), CdS16);
        var asFloat = PcmTiming.BytesForTime(TimeSpan.FromSeconds(1), CdFloat);

        // Assert
        Assert.Equal(asS16 * 2, asFloat);
    }

    [Fact]
    public void TimeForBytes_SameByteCountInS16AndFloat_IsHalfTheDurationInFloat()
    {
        // Arrange — one second's worth of 16-bit audio, reinterpreted as float
        var bytes = PcmTiming.BytesForTime(TimeSpan.FromSeconds(1), CdS16);

        // Act
        var asS16 = PcmTiming.TimeForBytes(bytes, CdS16);
        var asFloat = PcmTiming.TimeForBytes(bytes, CdFloat);

        // Assert
        Assert.Equal(TimeSpan.FromSeconds(1), asS16);
        Assert.Equal(TimeSpan.FromSeconds(0.5), asFloat);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void BytesForTime_NonPositiveTime_IsZero(double seconds)
    {
        // Act
        var bytes = PcmTiming.BytesForTime(TimeSpan.FromSeconds(seconds), CdS16);

        // Assert
        Assert.Equal(0, bytes);
    }

    [Fact]
    public void BytesForTime_InvalidFormat_IsZero()
    {
        // Act / Assert — an un-prerolled decoder reports a zero rate; it must not size a buffer
        Assert.Equal(0, PcmTiming.BytesForTime(TimeSpan.FromSeconds(1), CdS16 with { SampleRate = 0 }));
        Assert.Equal(0, PcmTiming.BytesForTime(TimeSpan.FromSeconds(1), CdS16 with { ChannelCount = 0 }));
    }

    [Theory]
    [InlineData(PcmSampleFormat.S16Le)]
    [InlineData(PcmSampleFormat.F32Le)]
    public void TimeForBytes_RoundTripsWithBytesForTime(PcmSampleFormat sampleFormat)
    {
        // Arrange — pick a whole number of frames so the conversion is exact
        var format = new PcmFormat(SampleRate, Stereo, sampleFormat);
        var original = TimeSpan.FromSeconds(12.5);
        var bytes = PcmTiming.BytesForTime(original, format);

        // Act
        var roundTripped = PcmTiming.TimeForBytes(bytes, format);

        // Assert — within one frame of the original
        Assert.True(Math.Abs((roundTripped - original).TotalSeconds) < 1.0 / SampleRate);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-100)]
    public void TimeForBytes_NonPositiveBytes_IsZero(long bytes)
    {
        // Act
        var time = PcmTiming.TimeForBytes(bytes, CdS16);

        // Assert
        Assert.Equal(TimeSpan.Zero, time);
    }

    [Fact]
    public void TimeForBytes_InvalidFormat_IsZero()
    {
        // Act / Assert
        Assert.Equal(TimeSpan.Zero, PcmTiming.TimeForBytes(1024, CdS16 with { SampleRate = 0 }));
        Assert.Equal(TimeSpan.Zero, PcmTiming.TimeForBytes(1024, CdS16 with { ChannelCount = 0 }));
    }

    [Fact]
    public void FramesBetween_ForwardGap_IsDurationTimesSampleRate()
    {
        // Act
        var frames = PcmTiming.FramesBetween(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3), SampleRate);

        // Assert
        Assert.Equal(2 * SampleRate, frames);
    }

    [Fact]
    public void FramesBetween_TargetAtOrBeforeFrom_IsZero()
    {
        // Act / Assert — never negative, so a no-op or backward seek asks for no fast-forward
        Assert.Equal(0, PcmTiming.FramesBetween(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5), SampleRate));
        Assert.Equal(0, PcmTiming.FramesBetween(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(2), SampleRate));
    }

    [Fact]
    public void FramesBetween_InvalidSampleRate_IsZero()
    {
        // Act
        var frames = PcmTiming.FramesBetween(TimeSpan.Zero, TimeSpan.FromSeconds(3), 0);

        // Assert
        Assert.Equal(0, frames);
    }
}
