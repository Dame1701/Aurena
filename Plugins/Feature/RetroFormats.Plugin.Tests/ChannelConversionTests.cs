// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using RetroFormats.Plugin.Engine.Mixer;

namespace RetroFormats.Plugin.Tests;

// Pins the pure value conversions on the software mixer's Channel — the Amiga period→frequency and
// volume scaling formulas plus the input-range guards. These are deterministic arithmetic with no
// audio device or GStreamer involvement, so they are cheap regression anchors for the ported engine.
public sealed class ChannelConversionTests
{
    // ── Amiga period → frequency (freq = 3546895 / period, min period 113) ──────

    [Fact]
    public void SetAmigaPeriod_ConvertsPeriodToFrequency()
    {
        // Arrange
        var channel = new Channel();

        // Act
        channel.SetAmigaPeriod(856); // a common ProTracker C-2 period

        // Assert
        Assert.Equal(3546895u / 856u, channel.GetFrequency());
    }

    [Fact]
    public void SetAmigaPeriod_ClampsPeriodsBelow113()
    {
        // Arrange
        var channel = new Channel();

        // Act
        channel.SetAmigaPeriod(50); // below the 113 floor

        // Assert
        Assert.Equal(3546895u / 113u, channel.GetFrequency());
    }

    [Fact]
    public void SetAmigaPeriod_ZeroPeriodSilencesChannel()
    {
        // Arrange
        var channel = new Channel();
        channel.SetAmigaPeriod(856);

        // Act
        channel.SetAmigaPeriod(0);

        // Assert
        Assert.Equal(0u, channel.GetFrequency());
    }

    [Fact]
    public void SetFrequency_IsStoredVerbatim()
    {
        // Arrange
        var channel = new Channel();

        // Act
        channel.SetFrequency(22050);

        // Assert
        Assert.Equal(22050u, channel.GetFrequency());
    }

    // ── Volume ───────────────────────────────────────────────────────────────────

    [Fact]
    public void SetAmigaVolume_ScalesBy4()
    {
        // Arrange
        var channel = new Channel();

        // Act
        channel.SetAmigaVolume(64); // Amiga max

        // Assert
        Assert.Equal(256, channel.GetVolume()); // mixer max
    }

    [Theory]
    [InlineData(65)]
    [InlineData(100)]
    public void SetAmigaVolume_RejectsOutOfRange(ushort vol)
    {
        // Arrange
        var channel = new Channel();

        // Act / Assert
        Assert.Throws<ArgumentException>(() => channel.SetAmigaVolume(vol));
    }

    [Fact]
    public void SetVolume_AcceptsFullMixerRange()
    {
        // Arrange
        var channel = new Channel();

        // Act
        channel.SetVolume(256);

        // Assert
        Assert.Equal(256, channel.GetVolume());
    }

    [Fact]
    public void SetVolume_RejectsAboveMax()
    {
        // Arrange
        var channel = new Channel();

        // Act / Assert
        Assert.Throws<ArgumentException>(() => channel.SetVolume(257));
    }

    // ── Position ─────────────────────────────────────────────────────────────────

    [Fact]
    public void SetPosition_NegativeAbsolute_Throws()
    {
        // Arrange
        var channel = new Channel();

        // Act / Assert
        Assert.Throws<ArgumentException>(() => channel.SetPosition(-1, false));
    }

    [Fact]
    public void SetPosition_NegativeRelative_IsAllowed()
    {
        // Arrange
        var channel = new Channel();

        // Act
        channel.SetPosition(-10, true);

        // Assert
        Assert.Equal(-10, channel.GetSamplePosition());
    }

    // ── State flags ──────────────────────────────────────────────────────────────

    [Fact]
    public void Mute_MarksMutedAndInactive()
    {
        // Arrange
        var channel = new Channel();

        // Act
        channel.Mute();

        // Assert
        Assert.True(channel.IsMuted);
        Assert.False(channel.IsActive);
    }

    [Fact]
    public void SetSampleNumber_RoundTrips()
    {
        // Arrange
        var channel = new Channel();

        // Act
        channel.SetSampleNumber(7);

        // Assert
        Assert.Equal(7, channel.GetSampleNumber());
    }
}