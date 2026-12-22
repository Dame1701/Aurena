// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;

namespace Aurena.Tests.Core;

public class StringExtensionsTests
{
    private static readonly string[] Articles = ["The ", "A ", "An "];

    [Theory]
    [InlineData("The Wall", "Wall")]
    [InlineData("A Night at the Opera", "Night at the Opera")]
    [InlineData("An Innocent Man", "Innocent Man")]
    public void StripLeadingArticle_RemovesLeadingArticle(string input, string expected)
    {
        // Act
        var result = input.StripLeadingArticle(Articles);

        // Assert
        Assert.Equal(expected, result);
    }

    [Fact]
    public void StripLeadingArticle_IsCaseInsensitive()
    {
        // Act
        var result = "the wall".StripLeadingArticle(Articles);

        // Assert
        Assert.Equal("wall", result);
    }

    [Fact]
    public void StripLeadingArticle_LeavesNonArticleUnchanged()
    {
        // Act
        var result = "Wish You Were Here".StripLeadingArticle(Articles);

        // Assert
        Assert.Equal("Wish You Were Here", result);
    }

    [Fact]
    public void StripLeadingArticle_DoesNotStripArticlePrefixWithoutWordBoundary()
    {
        // Act
        var result = "Theory".StripLeadingArticle(Articles);

        // Assert
        Assert.Equal("Theory", result);
    }

    [Fact]
    public void StripLeadingArticle_WithNoArticlesLeavesValueUnchanged()
    {
        // Act
        var result = "The Wall".StripLeadingArticle([]);

        // Assert
        Assert.Equal("The Wall", result);
    }
}