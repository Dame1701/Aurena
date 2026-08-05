// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core;

namespace Aurena.Tests.Core;

public class PcmTimingTests
{
    private const int SampleRate = 44100;
    private const int Stereo = 2;

    [Fact]
    public void BytesForTime_OneSecondStereo_IsSampleRateTimesFrameSize()
    {
        // Act
        var bytes = PcmTiming.BytesForTime(TimeSpan.FromSeconds(1), SampleRate, Stereo);

        // Assert
        Assert.Equal(44100 * 2 * 2, bytes);
    }

    [Fact]
    public void BytesForTime_Mono_HalfOfStereo()
    {
        // Act
        var mono = PcmTiming.BytesForTime(TimeSpan.FromSeconds(1), SampleRate, 1);
        var stereo = PcmTiming.BytesForTime(TimeSpan.FromSeconds(1), SampleRate, Stereo);

        // Assert
        Assert.Equal(stereo / 2, mono);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void BytesForTime_NonPositiveTime_IsZero(double seconds)
    {
        // Act
        var bytes = PcmTiming.BytesForTime(TimeSpan.FromSeconds(seconds), SampleRate, Stereo);

        // Assert
        Assert.Equal(0, bytes);
    }

    [Fact]
    public void BytesForTime_InvalidFormat_IsZero()
    {
        // Act / Assert
        Assert.Equal(0, PcmTiming.BytesForTime(TimeSpan.FromSeconds(1), 0, Stereo));
        Assert.Equal(0, PcmTiming.BytesForTime(TimeSpan.FromSeconds(1), SampleRate, 0));
    }

    [Fact]
    public void TimeForBytes_RoundTripsWithBytesForTime()
    {
        // Arrange — pick a whole number of frames so the conversion is exact
        var original = TimeSpan.FromSeconds(12.5);
        var bytes = PcmTiming.BytesForTime(original, SampleRate, Stereo);

        // Act
        var roundTripped = PcmTiming.TimeForBytes(bytes, SampleRate, Stereo);

        // Assert — within one frame of the original
        Assert.True(Math.Abs((roundTripped - original).TotalSeconds) < 1.0 / SampleRate);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-100)]
    public void TimeForBytes_NonPositiveBytes_IsZero(long bytes)
    {
        // Act
        var time = PcmTiming.TimeForBytes(bytes, SampleRate, Stereo);

        // Assert
        Assert.Equal(TimeSpan.Zero, time);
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