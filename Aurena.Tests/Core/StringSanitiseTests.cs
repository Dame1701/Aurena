// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;

namespace Aurena.Tests.Core;

// Covers the parenthesis-stripping helpers used to clean noisy track/album titles before matching.
public class StringSanitiseTests
{
    [Fact]
    public void FilterOutTextInParenthesis_RemovesRoundBracketSection()
    {
        // Arrange / Act
        var result = "Song (Remastered 2009)".FilterOutTextInParenthesis();

        // Assert
        Assert.Equal("Song", result);
    }

    [Fact]
    public void FilterOutTextInSquareParenthesis_RemovesSquareBracketSection()
    {
        // Arrange / Act
        var result = "Song [Live]".FilterOutTextInSquareParenthesis();

        // Assert
        Assert.Equal("Song", result);
    }

    [Fact]
    public void SanatiseName_StripsBothBracketTypesAndTrims()
    {
        // Arrange / Act
        var result = "Song (Remix) [Explicit]".SanatiseName();

        // Assert
        Assert.Equal("Song", result);
    }

    [Fact]
    public void SanatiseName_LeavesCleanNameUnchanged()
    {
        // Arrange / Act
        var result = "Clean Title".SanatiseName();

        // Assert
        Assert.Equal("Clean Title", result);
    }
}