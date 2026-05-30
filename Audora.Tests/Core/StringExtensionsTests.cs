using Audora.Core;

namespace Audora.Tests.Core;

public class StringExtensionsTests
{
    private static readonly string[] Articles = ["The ", "A ", "An "];

    [Theory]
    [InlineData("The Wall", "Wall")]
    [InlineData("A Night at the Opera", "Night at the Opera")]
    [InlineData("An Innocent Man", "Innocent Man")]
    public void StripLeadingArticle_RemovesLeadingArticle(string input, string expected)
    {
        Assert.Equal(expected, input.StripLeadingArticle(Articles));
    }

    [Fact]
    public void StripLeadingArticle_IsCaseInsensitive()
    {
        Assert.Equal("wall", "the wall".StripLeadingArticle(Articles));
    }

    [Fact]
    public void StripLeadingArticle_LeavesNonArticleUnchanged()
    {
        Assert.Equal("Wish You Were Here", "Wish You Were Here".StripLeadingArticle(Articles));
    }

    [Fact]
    public void StripLeadingArticle_DoesNotStripArticlePrefixWithoutWordBoundary()
    {
        Assert.Equal("Theory", "Theory".StripLeadingArticle(Articles));
    }

    [Fact]
    public void StripLeadingArticle_WithNoArticlesLeavesValueUnchanged()
    {
        Assert.Equal("The Wall", "The Wall".StripLeadingArticle([]));
    }
}
