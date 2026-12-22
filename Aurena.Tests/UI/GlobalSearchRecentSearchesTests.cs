// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Tests.UI;

// The rolling recent-searches list rule (GlobalSearchViewModel.WithRecorded): most-recent-first, a
// case-insensitive re-search moves the term up rather than duplicating it, blanks are ignored, and the
// list never grows past its cap (oldest drops off the bottom).
public sealed class GlobalSearchRecentSearchesTests
{
    [Fact]
    public void NewTerm_GoesToFront()
    {
        var result = GlobalSearchViewModel.WithRecorded(["beatles", "bowie"], "clash", 20);

        Assert.Equal<string>(["clash", "beatles", "bowie"], result);
    }

    [Fact]
    public void ExistingTerm_MovesToFront_WithoutDuplicating()
    {
        var result = GlobalSearchViewModel.WithRecorded(["beatles", "bowie", "clash"], "bowie", 20);

        Assert.Equal<string>(["bowie", "beatles", "clash"], result);
    }

    [Fact]
    public void ExistingTerm_MatchIsCaseInsensitive_AndKeepsTheNewCasing()
    {
        var result = GlobalSearchViewModel.WithRecorded(["Beatles", "Bowie"], "BEATLES", 20);

        Assert.Equal<string>(["BEATLES", "Bowie"], result);
    }

    [Fact]
    public void Term_IsTrimmed()
    {
        var result = GlobalSearchViewModel.WithRecorded([], "  clash  ", 20);

        Assert.Equal<string>(["clash"], result);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void BlankTerm_IsIgnored(string blank)
    {
        var result = GlobalSearchViewModel.WithRecorded(["beatles"], blank, 20);

        Assert.Equal<string>(["beatles"], result);
    }

    [Fact]
    public void List_IsCapped_DroppingTheOldest()
    {
        var existing = Enumerable.Range(1, 20).Select(i => $"term{i}").ToArray();

        var result = GlobalSearchViewModel.WithRecorded(existing, "newest", 20);

        Assert.Equal(20, result.Length);
        Assert.Equal("newest", result[0]);
        Assert.DoesNotContain("term20", result); // the previously-oldest fell off the bottom
    }
}