// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Globalization;
using Aurena.UI.ValueConverters;

namespace Aurena.Tests.ValueConverters;

public class TrackNumberConverterTests
{
    [Theory]
    [InlineData(1, "1.")]
    [InlineData(12, "12.")]
    [InlineData(147, "147.")]
    [InlineData(1007, "1007.")]
    public void Convert_PointsAWholeNumber(int number, string expected)
    {
        // Act
        var text = Convert(number);

        // Assert
        Assert.Equal(expected, text);
    }

    [Fact]
    public void Convert_PointsANumberAlreadyRenderedAsText()
    {
        // Arrange  (podcast episode numbers arrive pre-formatted)
        // Act
        var text = Convert("372");

        // Assert
        Assert.Equal("372.", text);
    }

    [Fact]
    public void Convert_LeavesADecimalUnpointed()
    {
        // Arrange  (a half-episode: "199.5." reads as a second decimal point, not a full stop)
        // Act
        var text = Convert("199.5");

        // Assert
        Assert.Equal("199.5", text);
    }

    [Fact]
    public void Convert_LeavesTheUnnumberedPlaceholderAlone()
    {
        // Act
        var text = Convert("--");

        // Assert
        Assert.Equal("--", text);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Convert_YieldsNothingForAnAbsentNumber(string? value)
    {
        // Act
        var text = Convert(value);

        // Assert
        Assert.Equal(string.Empty, text);
    }

    private static object Convert(object? value)
        => TrackNumberConverter.Instance.Convert(value, typeof(string), null, CultureInfo.InvariantCulture);
}
