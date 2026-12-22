// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;
using Podcast.Plugin.Data.Repository;
using Podcast.Plugin.Search;

namespace Podcast.Plugin.Tests;

// The podcast provider maps the repository's matched feeds + downloaded episodes into the host's unified
// GlobalSearchResults. These tests pin that mapping: a feed hit opens the show with no focused episode; a
// downloaded-episode hit opens its feed focused on the episode, badged with the file's format.
public sealed class PodcastGlobalSearchProviderTests
{
    [Fact]
    public void Map_feed_hit_opens_the_show_with_no_focused_episode()
    {
        // Arrange
        var collectionId = Guid.NewGuid();
        var results = new PodcastLibrarySearchResults(
            [new PodcastFeedHit(collectionId, "The Daily", "The New York Times")], []);

        // Act
        var mapped = PodcastGlobalSearchProvider.Map(results);

        // Assert
        var result = Assert.Single(mapped);
        Assert.Equal("The Daily", result.Title);
        Assert.Equal("The New York Times", result.Subtitle);
        Assert.Equal("Podcast", result.Badge.Label);
        Assert.Equal(collectionId, result.CollectionId);
        Assert.Null(result.FocusTrackId);
        // A coverless feed tile falls back to the Podcasts tab's identity glyph.
        Assert.Equal("MicrophoneStage", result.FallbackIcon);
    }

    [Fact]
    public void Map_episode_hit_opens_its_feed_focused_on_the_episode_with_the_file_format_badge()
    {
        // Arrange
        var feedCollectionId = Guid.NewGuid();
        var episodeId = TrackId.Generate();
        var results = new PodcastLibrarySearchResults(
            [],
            [new PodcastEpisodeHit(episodeId, "Episode 42", "MP3", feedCollectionId, "The Daily")]);

        // Act
        var mapped = PodcastGlobalSearchProvider.Map(results);

        // Assert
        var result = Assert.Single(mapped);
        Assert.Equal("Episode 42", result.Title);
        Assert.Equal("The Daily", result.Subtitle);
        Assert.Equal("MP3", result.Badge.Label);
        Assert.Equal(feedCollectionId, result.CollectionId);
        Assert.Equal(episodeId, result.FocusTrackId);
    }

    [Fact]
    public void Map_feed_hit_with_no_author_has_no_subtitle()
    {
        // Arrange
        var results = new PodcastLibrarySearchResults(
            [new PodcastFeedHit(Guid.NewGuid(), "Untitled Show", "")], []);

        // Act
        var mapped = PodcastGlobalSearchProvider.Map(results);

        // Assert
        var result = Assert.Single(mapped);
        Assert.Null(result.Subtitle);
    }

    [Fact]
    public void Map_returns_feed_hits_before_episode_hits()
    {
        // Arrange
        var feedCollectionId = Guid.NewGuid();
        var results = new PodcastLibrarySearchResults(
            [new PodcastFeedHit(feedCollectionId, "The Daily", "NYT")],
            [new PodcastEpisodeHit(TrackId.Generate(), "Episode 42", "MP3", feedCollectionId, "The Daily")]);

        // Act
        var mapped = PodcastGlobalSearchProvider.Map(results);

        // Assert
        Assert.Equal(2, mapped.Count);
        Assert.Null(mapped[0].FocusTrackId);
        Assert.NotNull(mapped[1].FocusTrackId);
    }

    [Fact]
    public void Map_returns_empty_when_there_are_no_hits()
    {
        // Arrange
        var results = new PodcastLibrarySearchResults([], []);

        // Act
        var mapped = PodcastGlobalSearchProvider.Map(results);

        // Assert
        Assert.Empty(mapped);
    }
}