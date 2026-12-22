// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Extensions;

namespace Aurena.Tests.Core;

// ToFormattedTime drives the track/elapsed time labels: mm:ss under an hour, hh:mm:ss at or above.
public class TimeSpanExtensionsTests
{
    [Fact]
    public void ToFormattedTime_UnderAnHour_UsesMinutesSeconds()
    {
        // Arrange / Act
        var formatted = TimeSpan.FromSeconds(225).ToFormattedTime();

        // Assert
        Assert.Equal("03:45", formatted);
    }

    [Fact]
    public void ToFormattedTime_ZeroPadsMinutesAndSeconds()
    {
        // Arrange / Act
        var formatted = TimeSpan.FromSeconds(5).ToFormattedTime();

        // Assert
        Assert.Equal("00:05", formatted);
    }

    [Fact]
    public void ToFormattedTime_OneHourOrMore_IncludesHours()
    {
        // Arrange / Act
        var formatted = new TimeSpan(1, 2, 3).ToFormattedTime();

        // Assert
        Assert.Equal("01:02:03", formatted);
    }

    [Fact]
    public void ToFormattedTime_AlwaysShowHours_IncludesHoursUnderAnHour()
    {
        // Arrange / Act
        var formatted = TimeSpan.FromSeconds(225).ToFormattedTime(alwaysShowHours: true);

        // Assert
        Assert.Equal("00:03:45", formatted);
    }
}