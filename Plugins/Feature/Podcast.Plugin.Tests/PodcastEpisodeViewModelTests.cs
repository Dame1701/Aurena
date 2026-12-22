// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Podcast.Plugin.Data.Models;
using Podcast.Plugin.Episodes;

namespace Podcast.Plugin.Tests;

public class PodcastEpisodeViewModelTests
{
    [Fact]
    public void EpisodeNumberText_ShowsThePublishersNumber()
    {
        // Arrange
        var vm = CreateViewModel(new PodcastEpisode { Name = "Episode Twelve", EpisodeNumber = 12 });

        // Act
        var text = vm.EpisodeNumberText;

        // Assert
        Assert.Equal("12", text);
    }

    [Fact]
    public void EpisodeNumberText_ShowsADashWhenTheFeedCarriesNoNumber()
    {
        // Arrange  (the column still has to occupy its width so titles stay aligned)
        var vm = CreateViewModel(new PodcastEpisode { Name = "Unnumbered", EpisodeNumber = null });

        // Act
        var text = vm.EpisodeNumberText;

        // Assert
        Assert.Equal("--", text);
    }

    [Fact]
    public void EpisodeNumberText_IgnoresTheFeedOrderIndex()
    {
        // Arrange  (Index is only the position in the feed and shifts as episodes are published, so it
        // must never stand in for a real episode number)
        var vm = CreateViewModel(new PodcastEpisode { Name = "Latest", Index = 0, EpisodeNumber = null });

        // Act
        var text = vm.EpisodeNumberText;

        // Assert
        Assert.Equal("--", text);
    }

    [Fact]
    public void EpisodeNumberText_PrefersTheTitleNumberWhenTheFeedNumbersItsTitles()
    {
        // Arrange  (Beef And Dairy tags every feed item, so its tag runs ahead of its own title numbering)
        var episode = new PodcastEpisode { Name = "Episode 137 - Dean Lamp Walks Free", EpisodeNumber = 146 };

        // Act
        var text = CreateViewModel(episode, feedNumbersTitles: true).EpisodeNumberText;

        // Assert
        Assert.Equal("137", text);
    }

    [Fact]
    public void EpisodeNumberText_ShowsADashForAnUnnumberedTitleWhenTheFeedNumbersItsTitles()
    {
        // Arrange  (a bonus item in a show that numbers its episodes — the tag's running count is not
        // this item's episode number, so falling back to it would invent one)
        var episode = new PodcastEpisode { Name = "King Penagor Has Live Show Questions", EpisodeNumber = 145 };

        // Act
        var text = CreateViewModel(episode, feedNumbersTitles: true).EpisodeNumberText;

        // Assert
        Assert.Equal("--", text);
    }

    [Fact]
    public void EpisodeNumberText_FallsBackToTheTagWhenTheFeedDoesNotNumberItsTitles()
    {
        // Arrange  (Jimmy Carr never numbers a title, so the tag is all there is)
        var episode = new PodcastEpisode { Name = "All You Can Eat... Really?!", EpisodeNumber = 61 };

        // Act
        var text = CreateViewModel(episode, feedNumbersTitles: false).EpisodeNumberText;

        // Assert
        Assert.Equal("61", text);
    }

    [Fact]
    public void MetadataText_NamesTheSeasonBesideTheDate()
    {
        // Arrange  (Bill Nighy runs two seasons of ten, each numbered 1..10 — the season is what tells
        // two episode 4s apart, and it reads as context beside the date rather than in the number column)
        var episode = new PodcastEpisode
        {
            Name = "Just Go Limp",
            EpisodeNumber = 4,
            SeasonNumber = 2,
            PublishedAt = new DateTimeOffset(2025, 11, 4, 0, 0, 0, TimeSpan.Zero)
        };

        // Act
        var vm = CreateViewModel(episode);

        // Assert
        Assert.Equal("4", vm.EpisodeNumberText);
        Assert.StartsWith("Season 2 · ", vm.MetadataText, StringComparison.Ordinal);
    }

    [Fact]
    public void MetadataText_IsJustTheDateForAShowWithoutSeasons()
    {
        // Arrange
        var episode = new PodcastEpisode
        {
            Name = "All You Can Eat",
            PublishedAt = new DateTimeOffset(2025, 8, 12, 0, 0, 0, TimeSpan.Zero)
        };

        // Act
        var text = CreateViewModel(episode).MetadataText;

        // Assert
        Assert.DoesNotContain("Season", text, StringComparison.Ordinal);
    }

    [Fact]
    public void MetadataText_NamesTheSeasonAloneWhenTheItemHasNoDate()
    {
        // Arrange
        var episode = new PodcastEpisode { Name = "Undated", SeasonNumber = 3 };

        // Act
        var text = CreateViewModel(episode).MetadataText;

        // Assert
        Assert.Equal("Season 3", text);
    }

    [Fact]
    public void EpisodeNumberText_LeavesTheNumberBareWhenTheShowHasNoSeasons()
    {
        // Arrange
        var episode = new PodcastEpisode { Name = "All You Can Eat", EpisodeNumber = 61, SeasonNumber = null };

        // Act
        var text = CreateViewModel(episode).EpisodeNumberText;

        // Assert
        Assert.Equal("61", text);
    }

    [Fact]
    public void EpisodeNumberText_KeepsAHalfEpisodeDistinctFromTheEpisodeItFollows()
    {
        // Arrange  (Retro Asylum slots interstitials in as "Ep 97.5"; truncating collides with real ep 97)
        var episode = new PodcastEpisode { Name = "Ep 97.5 - Pickford Brothers Interview" };

        // Act
        var text = CreateViewModel(episode, feedNumbersTitles: true).EpisodeNumberText;

        // Assert
        Assert.Equal("97.5", text);
    }

    private static PodcastEpisodeViewModel CreateViewModel(PodcastEpisode episode, bool feedNumbersTitles = false)
        => new(episode, _ => { }, _ => Task.CompletedTask) { FeedNumbersTitles = feedNumbersTitles };
}
