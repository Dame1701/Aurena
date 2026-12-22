// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Configuration;

namespace Aurena.Tests.Configuration;

// Pins the crossfade-eligibility rule shared by the routing engine (when to begin a fade) and the
// transport (how much of the progress bar to reserve for the fade window). The two used to gate on
// different rules — the engine on >= 2x the fade, the transport on > 1x — so a track between those
// two thresholds (e.g. 9s with a 5s fade) showed a bar shortened for a fade that never fired and
// then stuck at 100% until the real end. These lock the single boundary so they can't drift apart.
public class CrossfadeSettingsTests
{
    [Fact]
    public void WillCrossfade_Disabled_IsFalseEvenForLongTrack()
    {
        Assert.False(CrossfadeSettings.WillCrossfade(false, 5, TimeSpan.FromMinutes(5)));
    }

    [Theory]
    [InlineData(5, 4)] // sub-fade — far too short
    [InlineData(5, 9)] // in the (fade, 2*fade) gap — the bug's case
    [InlineData(5, 9.9)] // just under twice the fade
    public void WillCrossfade_TrackShorterThanTwiceTheFade_IsFalse(int fadeSeconds, double trackSeconds)
    {
        Assert.False(CrossfadeSettings.WillCrossfade(true, fadeSeconds, TimeSpan.FromSeconds(trackSeconds)));
    }

    [Theory]
    [InlineData(5, 10)] // exactly twice the fade — eligible
    [InlineData(5, 60)] // comfortably long
    public void WillCrossfade_TrackAtLeastTwiceTheFade_IsTrue(int fadeSeconds, double trackSeconds)
    {
        Assert.True(CrossfadeSettings.WillCrossfade(true, fadeSeconds, TimeSpan.FromSeconds(trackSeconds)));
    }

    [Fact]
    public void WillCrossfade_FadeSecondsFlooredAtOne_SoAZeroFadeStillNeedsTwoSeconds()
    {
        // The engine floors the window at 1s; a 1.9s track is still ineligible, a 2s one is eligible.
        Assert.False(CrossfadeSettings.WillCrossfade(true, 0, TimeSpan.FromSeconds(1.9)));
        Assert.True(CrossfadeSettings.WillCrossfade(true, 0, TimeSpan.FromSeconds(2)));
    }

    [Fact]
    public void WillCrossfade_InstanceMethod_MatchesStatic()
    {
        var settings = new CrossfadeSettings
        {
            Enabled = true,
            DurationSeconds = 5
        };

        Assert.False(settings.WillCrossfade(TimeSpan.FromSeconds(9)));
        Assert.True(settings.WillCrossfade(TimeSpan.FromSeconds(10)));
    }
}