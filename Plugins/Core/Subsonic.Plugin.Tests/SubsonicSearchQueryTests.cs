// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Subsonic.Plugin.Tests;

public sealed class SubsonicSearchQueryTests
{
    [Theory]
    [InlineData("\"\"")] // Symfonium sends query="" (two literal quote characters) to mean "everything"
    [InlineData("*")]
    [InlineData("   ")]
    [InlineData("\"*\"")]
    public void NormaliseQuery_EnumerateEverythingIdiom_BecomesEmpty(string query)
    {
        // Act
        var normalised = SubsonicSearchEndpoints.NormaliseQuery(query);

        // Assert
        Assert.Empty(normalised);
    }

    [Fact]
    public void NormaliseQuery_MissingQuery_BecomesEmpty()
    {
        // Act / Assert
        Assert.Empty(SubsonicSearchEndpoints.NormaliseQuery(null));
    }

    [Theory]
    [InlineData("  yesterday ", "yesterday")]
    [InlineData("\"yesterday\"", "yesterday")]
    public void NormaliseQuery_RealTerm_KeepsTheTerm(string query, string expected)
    {
        // Act / Assert
        Assert.Equal(expected, SubsonicSearchEndpoints.NormaliseQuery(query));
    }
}
