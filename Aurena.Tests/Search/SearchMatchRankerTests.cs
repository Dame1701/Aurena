// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Search;

namespace Aurena.Tests.Search;

// The shared relevance ranker for global search. Classify puts a single candidate into a match tier;
// Order merges and ranks a set so results from different plugins compare in one list. These tests pin the
// tier table, the case-insensitive/trim/empty rules, and the (tier, then text) ordering with its tie-break.
public sealed class SearchMatchRankerTests
{
    [Theory]
    [InlineData("Dark Side", "Dark Side", MatchTier.ExactTitle)]
    [InlineData("dark side", "Dark Side", MatchTier.ExactTitle)]
    [InlineData("Dark", "Dark Side of the Moon", MatchTier.TitlePrefix)]
    [InlineData("Side", "Dark Side of the Moon", MatchTier.WordPrefix)]
    [InlineData("ar", "Dark Side of the Moon", MatchTier.Substring)]
    [InlineData("Wish", "Dark Side of the Moon", MatchTier.None)]
    public void Classify_places_candidate_in_expected_tier(string query, string candidate, MatchTier expected)
    {
        // Arrange
        // Act
        var tier = SearchMatchRanker.Classify(query, candidate);

        // Assert
        Assert.Equal(expected, tier);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Classify_treats_blank_query_as_no_match(string blankQuery)
    {
        // Arrange
        // Act
        var tier = SearchMatchRanker.Classify(blankQuery, "Dark Side of the Moon");

        // Assert
        Assert.Equal(MatchTier.None, tier);
    }

    [Fact]
    public void Classify_trims_surrounding_whitespace_from_query()
    {
        // Arrange
        // Act
        var tier = SearchMatchRanker.Classify("  Dark  ", "Dark Side of the Moon");

        // Assert
        Assert.Equal(MatchTier.TitlePrefix, tier);
    }

    [Theory]
    [InlineData("floyd", MatchTier.WordPrefix)]
    [InlineData("dark", MatchTier.TitlePrefix)]
    [InlineData("nothing", MatchTier.None)]
    public void ClassifyBest_takes_the_strongest_tier_across_fields(string query, MatchTier expected)
    {
        // Arrange
        string?[] titleThenArtist = ["Dark Side of the Moon", "Pink Floyd"];

        // Act
        var tier = SearchMatchRanker.ClassifyBest(query, titleThenArtist);

        // Assert
        Assert.Equal(expected, tier);
    }

    [Fact]
    public void ClassifyBest_skips_null_fields()
    {
        // Arrange
        string?[] fieldsWithNulls = [null, "Dark Side of the Moon", null];

        // Act
        var tier = SearchMatchRanker.ClassifyBest("dark", fieldsWithNulls);

        // Assert
        Assert.Equal(MatchTier.TitlePrefix, tier);
    }

    [Fact]
    public void Order_ranks_a_row_that_matches_only_on_a_later_field()
    {
        // Arrange — the title does not match "floyd", only the second field does.
        var rows = new[]
        {
            new Row("Wish You Were Here", "Pink Floyd"),
            new Row("Abbey Road", "The Beatles")
        };

        // Act
        var ordered = SearchMatchRanker.Order(rows, "floyd", r => [r.Title, r.Artist], r => r.Title);

        // Assert
        var row = Assert.Single(ordered);
        Assert.Equal("Wish You Were Here", row.Title);
    }

    [Fact]
    public void Order_ranks_stronger_tiers_before_weaker_ones()
    {
        // Arrange
        var candidates = new[]
        {
            TestData.Substring,
            TestData.WordPrefix,
            TestData.Exact,
            TestData.TitlePrefix
        };

        // Act
        var ordered = SearchMatchRanker.Order(candidates, TestData.Query, c => [c], c => c);

        // Assert
        Assert.Equal(
            new[]
            {
                TestData.Exact,
                TestData.TitlePrefix,
                TestData.WordPrefix,
                TestData.Substring
            },
            ordered);
    }

    [Fact]
    public void Order_excludes_non_matching_items()
    {
        // Arrange
        var candidates = new[]
        {
            TestData.Exact,
            TestData.NoMatch
        };

        // Act
        var ordered = SearchMatchRanker.Order(candidates, TestData.Query, c => [c], c => c);

        // Assert
        var single = Assert.Single(ordered);
        Assert.Equal(TestData.Exact, single);
    }

    [Fact]
    public void Order_breaks_ties_within_a_tier_alphabetically_ignoring_case()
    {
        // Arrange
        var candidates = new[]
        {
            "ark Zephyr",
            "Ark Alpha",
            "ark beta"
        };

        // Act
        var ordered = SearchMatchRanker.Order(candidates, TestData.Query, c => [c], c => c);

        // Assert
        Assert.Equal(new[]
        {
            "Ark Alpha",
            "ark beta",
            "ark Zephyr"
        }, ordered);
    }

    [Fact]
    public void Order_returns_empty_for_a_blank_query()
    {
        // Arrange
        var candidates = new[]
        {
            TestData.Exact,
            TestData.TitlePrefix
        };

        // Act
        var ordered = SearchMatchRanker.Order(candidates, "  ", c => [c], c => c);

        // Assert
        Assert.Empty(ordered);
    }

    private sealed record Row(string Title, string? Artist);

    private static class TestData
    {
        public const string Query = "ark";
        public const string Exact = "ark";
        public const string TitlePrefix = "arkham";
        public const string WordPrefix = "the ark";
        public const string Substring = "dark";
        public const string NoMatch = "wish you were here";
    }
}