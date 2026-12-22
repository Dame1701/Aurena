// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Xml.Linq;
using Podcast.Plugin.Feeds;

namespace Podcast.Plugin.Tests;

public class RssPodcastFeedReaderTests
{
    private const string SampleRss =
        """
        <rss xmlns:itunes="http://www.itunes.com/dtds/podcast-1.0.dtd">
          <channel>
            <title>Test Show</title>
            <description>A test podcast.</description>
            <itunes:author>Jane Host</itunes:author>
            <itunes:image href="https://example.com/art.jpg"/>
            <itunes:category text="Technology"/>
            <item>
              <title>Episode One</title>
              <enclosure url="https://example.com/ep1.mp3" length="1234" type="audio/mpeg"/>
              <itunes:duration>1:02:03</itunes:duration>
              <itunes:episode>12</itunes:episode>
              <itunes:season>2</itunes:season>
              <pubDate>Wed, 01 Jan 2025 10:00:00 +0000</pubDate>
              <guid>guid-1</guid>
            </item>
            <item>
              <title>Episode Two</title>
              <enclosure url="https://example.com/ep2.mp3" length="2345" type="audio/mpeg"/>
              <itunes:duration>185</itunes:duration>
              <pubDate>Thu, 02 Jan 2025 10:00:00 +0000</pubDate>
            </item>
            <item>
              <title>No Enclosure</title>
            </item>
          </channel>
        </rss>
        """;

    [Fact]
    public void ParseChannel_MapsFeedMetadata()
    {
        // Arrange
        var channel = XDocument.Parse(SampleRss).Root!.Element("channel")!;

        // Act
        var feed = RssPodcastFeedReader.ParseChannel(channel, "https://example.com/feed.xml");

        // Assert
        Assert.Equal("Test Show", feed.Name);
        Assert.Equal("Jane Host", feed.Artist);
        Assert.Equal("https://example.com/art.jpg", feed.ImageUrl);
        Assert.Equal("Technology", feed.Category);
        Assert.Equal("https://example.com/feed.xml", feed.FeedUrl);
    }

    [Fact]
    public void ParseChannel_SkipsItemsWithoutEnclosure()
    {
        // Arrange
        var channel = XDocument.Parse(SampleRss).Root!.Element("channel")!;

        // Act
        var feed = RssPodcastFeedReader.ParseChannel(channel, "https://example.com/feed.xml");

        // Assert
        Assert.Equal(2, feed.Episodes.Count);
    }

    [Fact]
    public void ParseChannel_ParsesHmsAndSecondsDurations()
    {
        // Arrange
        var channel = XDocument.Parse(SampleRss).Root!.Element("channel")!;

        // Act
        var feed = RssPodcastFeedReader.ParseChannel(channel, "https://example.com/feed.xml");

        // Assert
        Assert.Equal(new TimeSpan(1, 2, 3), feed.Episodes[0].Duration);
        Assert.Equal(TimeSpan.FromSeconds(185), feed.Episodes[1].Duration);
    }

    [Fact]
    public void ParseChannel_FallsBackToEnclosureUrlWhenGuidMissing()
    {
        // Arrange
        var channel = XDocument.Parse(SampleRss).Root!.Element("channel")!;

        // Act
        var feed = RssPodcastFeedReader.ParseChannel(channel, "https://example.com/feed.xml");

        // Assert
        Assert.Equal("guid-1", feed.Episodes[0].EpisodeGuid);
        Assert.Equal("https://example.com/ep2.mp3", feed.Episodes[1].EpisodeGuid);
        Assert.Equal(0, feed.Episodes[0].Index);
        Assert.Equal(1, feed.Episodes[1].Index);
    }

    [Fact]
    public void ParseChannel_ReadsItunesEpisodeNumber()
    {
        // Arrange
        var channel = XDocument.Parse(SampleRss).Root!.Element("channel")!;

        // Act
        var feed = RssPodcastFeedReader.ParseChannel(channel, "https://example.com/feed.xml");

        // Assert
        Assert.Equal(12, feed.Episodes[0].EpisodeNumber);
    }

    [Fact]
    public void ParseChannel_LeavesEpisodeNumberUnsetWhenTagMissing()
    {
        // Arrange  (many feeds omit itunes:episode entirely)
        var channel = XDocument.Parse(SampleRss).Root!.Element("channel")!;

        // Act
        var feed = RssPodcastFeedReader.ParseChannel(channel, "https://example.com/feed.xml");

        // Assert
        Assert.Null(feed.Episodes[1].EpisodeNumber);
    }

    [Fact]
    public void ParseChannel_LeavesEpisodeNumberUnsetWhenTagIsNotANumber()
    {
        // Arrange  (the tag is spec'd as an integer, but feeds put "Bonus"/"S2E4" in it)
        const string rss =
            """
            <rss xmlns:itunes="http://www.itunes.com/dtds/podcast-1.0.dtd">
              <channel>
                <title>Test Show</title>
                <item>
                  <title>Bonus Episode</title>
                  <enclosure url="https://example.com/bonus.mp3" length="1234" type="audio/mpeg"/>
                  <itunes:episode>Bonus</itunes:episode>
                </item>
              </channel>
            </rss>
            """;
        var channel = XDocument.Parse(rss).Root!.Element("channel")!;

        // Act
        var feed = RssPodcastFeedReader.ParseChannel(channel, "https://example.com/feed.xml");

        // Assert
        Assert.Null(feed.Episodes[0].EpisodeNumber);
    }
    [Fact]
    public void ParseChannel_ReadsItunesSeasonNumber()
    {
        // Arrange
        var channel = XDocument.Parse(SampleRss).Root!.Element("channel")!;

        // Act
        var feed = RssPodcastFeedReader.ParseChannel(channel, "https://example.com/feed.xml");

        // Assert
        Assert.Equal(2, feed.Episodes[0].SeasonNumber);
    }

    [Fact]
    public void ParseChannel_LeavesSeasonUnsetWhenTagMissing()
    {
        // Arrange  (a show with no seasons omits the tag entirely)
        var channel = XDocument.Parse(SampleRss).Root!.Element("channel")!;

        // Act
        var feed = RssPodcastFeedReader.ParseChannel(channel, "https://example.com/feed.xml");

        // Assert
        Assert.Null(feed.Episodes[1].SeasonNumber);
    }
}
