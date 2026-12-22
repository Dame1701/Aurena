// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Scrobbling.Plugin.Scrobbling;

namespace Scrobbling.Plugin.Tests;

public sealed class ScrobbleEligibilityTests
{
    [Fact]
    public void ThresholdFor_uses_half_the_track_below_four_minutes()
        => Assert.Equal(TimeSpan.FromMinutes(3), ScrobbleEligibility.ThresholdFor(TimeSpan.FromMinutes(6)));

    [Fact]
    public void ThresholdFor_caps_at_four_minutes_for_long_tracks()
        => Assert.Equal(TimeSpan.FromMinutes(4), ScrobbleEligibility.ThresholdFor(TimeSpan.FromMinutes(20)));

    [Theory]
    [InlineData(179, 360, false)] // 2:59 of a 6:00 track — just short of half
    [InlineData(180, 360, true)] // exactly half
    [InlineData(239, 1200, false)] // 3:59 of a 20:00 track — just short of the 4-minute cap
    [InlineData(240, 1200, true)] // exactly the 4-minute cap
    public void IsEligible_honours_the_half_or_four_minute_rule(int elapsedSeconds, int durationSeconds, bool expected)
        => Assert.Equal(expected,
            ScrobbleEligibility.IsEligible(TimeSpan.FromSeconds(elapsedSeconds), TimeSpan.FromSeconds(durationSeconds)));

    [Theory]
    [InlineData(30)] // exactly the floor
    [InlineData(20)]
    public void IsEligible_rejects_tracks_at_or_below_thirty_seconds_however_long_played(int durationSeconds)
        => Assert.False(ScrobbleEligibility.IsEligible(
            TimeSpan.FromSeconds(durationSeconds), TimeSpan.FromSeconds(durationSeconds)));

    [Fact]
    public void ElapsedFrom_converts_the_engine_percentage_against_real_duration()
        => Assert.Equal(TimeSpan.FromMinutes(3), ScrobbleEligibility.ElapsedFrom(50f, TimeSpan.FromMinutes(6)));

    [Theory]
    [InlineData(239, false)] // 3:59 of a looping tune — just short of the 4-minute mark
    [InlineData(240, true)] // reaches four minutes played
    public void IsEligible_scrobbles_an_unknown_length_track_after_four_minutes(int elapsedSeconds, bool expected)
        => Assert.Equal(expected,
            ScrobbleEligibility.IsEligible(TimeSpan.FromSeconds(elapsedSeconds), TimeSpan.Zero));
}