// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;

namespace Albums.Plugin.Tests;

// How well a MusicBrainz recording fits a file's tags, tested without any client.
public sealed class MatchScorerTests
{
    private static MusicBrainzRecording Recording(string title, string artist, double confidence)
        => new("rec", title, artist, "Album", 2000, 1, confidence, [], []);

    private static EmbeddedTags Tags(string title, string artist)
        => EmbeddedTags.Empty with { Title = title, Artist = artist };

    [Fact]
    public void TokenOverlap_IgnoresCaseAndPunctuation()
    {
        Assert.Equal(1.0, MatchScorer.TokenOverlap("Hello, World", "hello world"));
    }

    [Fact]
    public void TokenOverlap_IsTheSharedShareOfTheLongerName()
    {
        Assert.Equal(0.4, MatchScorer.TokenOverlap("Hello World", "Hello There Big World Today"), 3);
        Assert.Equal(0.5, MatchScorer.TokenOverlap("Hello World", "Hello"));
    }

    [Fact]
    public void TokenOverlap_OfAnEmptyName_IsZero()
    {
        Assert.Equal(0, MatchScorer.TokenOverlap("", "Anything"));
    }

    [Fact]
    public void AdjustedConfidence_WithNoTags_IsTheRecordingsOwn()
    {
        Assert.Equal(0.9, MatchScorer.AdjustedConfidence(Recording("Song", "Artist", 0.9), EmbeddedTags.Empty));
    }

    [Fact]
    public void AdjustedConfidence_WhenTheTagsAgree_IsUnchanged()
    {
        Assert.Equal(0.9, MatchScorer.AdjustedConfidence(Recording("Song", "Artist", 0.9), Tags("Song", "Artist")));
    }

    [Fact]
    public void AdjustedConfidence_WhenTheTagsDisagree_HalvesIt()
    {
        Assert.Equal(0.45, MatchScorer.AdjustedConfidence(Recording("Other", "Someone", 0.9), Tags("Song", "Artist")), 3);
    }

    [Fact]
    public void CombinedScore_PrefersTheRecordingTheTagsAgreeWith()
    {
        var tags = Tags("Song", "Artist");

        Assert.True(
            MatchScorer.CombinedScore(Recording("Song", "Artist", 0.7), tags)
            > MatchScorer.CombinedScore(Recording("Other", "Someone", 0.8), tags));
    }
}
