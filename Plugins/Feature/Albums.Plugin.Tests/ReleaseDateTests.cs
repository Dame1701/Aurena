// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;

namespace Albums.Plugin.Tests;

public sealed class ReleaseDateTests
{
    [Theory]
    [InlineData("1975", 1975u)]
    [InlineData("1975-11", 1975u)]
    [InlineData("1975-11-21", 1975u)]
    [InlineData("97", 0u)]
    [InlineData("abcd", 0u)]
    [InlineData("", 0u)]
    [InlineData(null, 0u)]
    public void YearOf_TakesTheLeadingFourDigits(string? date, uint expected)
    {
        Assert.Equal(expected, ReleaseDate.YearOf(date));
    }
}
