// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Search;
using AlbumEntity = Albums.Plugin.Data.Models.Album;
using AlbumSnapshot = Albums.Plugin.Data.Models.AlbumSnapshot;
using TrackEntity = Albums.Plugin.Data.Models.AlbumTrack;

namespace Albums.Plugin.Tests;

// The album provider maps the query service's raw album + track hits into the host's unified
// GlobalSearchResults. These tests pin that mapping: an album hit opens the album with no focused track; a
// track hit opens its album focused on the track and carries the file's format as its badge.
public sealed class AlbumGlobalSearchProviderTests
{
    [Fact]
    public void Map_album_hit_opens_the_album_with_no_focused_track()
    {
        // Arrange
        var album = new AlbumEntity("Dark Side of the Moon", "Pink Floyd", 1973);
        var snapshot = AlbumSnapshot.From(album);
        var results = new AlbumSearchResults([snapshot], []);

        // Act
        var mapped = AlbumGlobalSearchProvider.Map(results);

        // Assert
        var result = Assert.Single(mapped);
        Assert.Equal("Dark Side of the Moon", result.Title);
        Assert.Equal("Pink Floyd", result.Subtitle);
        Assert.Equal(TestData.AlbumBadge, result.Badge.Label);
        Assert.Equal(snapshot.CollectionId, result.CollectionId);
        Assert.Null(result.FocusTrackId);
        // A coverless album tile falls back to the Albums tab's identity glyph.
        Assert.Equal("VinylRecord", result.FallbackIcon);
    }

    [Fact]
    public void Map_track_hit_opens_its_album_focused_on_the_track_with_the_file_format_badge()
    {
        // Arrange
        var album = new AlbumEntity("Dark Side of the Moon", "Pink Floyd", 1973);
        var snapshot = AlbumSnapshot.From(album);
        var track = new TrackEntity("Time.flac")
        {
            Name = "Time",
            Index = 4
        };
        var trackResult = new TrackSearchResult(track, snapshot);
        var results = new AlbumSearchResults([], [trackResult]);

        // Act
        var mapped = AlbumGlobalSearchProvider.Map(results);

        // Assert
        var result = Assert.Single(mapped);
        Assert.Equal("Time", result.Title);
        Assert.Equal("Dark Side of the Moon", result.Subtitle);
        Assert.Equal("FLAC", result.Badge.Label);
        Assert.Equal(snapshot.CollectionId, result.CollectionId);
        Assert.Equal(trackResult.Track.Id, result.FocusTrackId);
    }

    [Fact]
    public void Map_derives_the_format_badge_from_the_file_extension_upper_cased()
    {
        // Arrange
        var snapshot = AlbumSnapshot.From(new AlbumEntity("Album", "Artist", 2000));
        var mp3 = new TrackSearchResult(new TrackEntity("song.mp3")
        {
            Name = "Song",
            Index = 1
        }, snapshot);

        // Act
        var mapped = AlbumGlobalSearchProvider.Map(new AlbumSearchResults([], [mp3]));

        // Assert
        var result = Assert.Single(mapped);
        Assert.Equal("MP3", result.Badge.Label);
        Assert.Equal("mp3", result.Badge.Key);
    }

    [Fact]
    public void Map_returns_album_hits_before_track_hits()
    {
        // Arrange
        var snapshot = AlbumSnapshot.From(new AlbumEntity("Album", "Artist", 2000));
        var track = new TrackSearchResult(new TrackEntity("song.flac")
        {
            Name = "Song",
            Index = 1
        }, snapshot);
        var results = new AlbumSearchResults([snapshot], [track]);

        // Act
        var mapped = AlbumGlobalSearchProvider.Map(results);

        // Assert
        Assert.Equal(2, mapped.Count);
        Assert.Null(mapped[0].FocusTrackId);
        Assert.NotNull(mapped[1].FocusTrackId);
    }

    [Fact]
    public void Map_returns_empty_when_there_are_no_hits()
    {
        // Arrange
        var results = new AlbumSearchResults([], []);

        // Act
        var mapped = AlbumGlobalSearchProvider.Map(results);

        // Assert
        Assert.Empty(mapped);
    }

    private static class TestData
    {
        public const string AlbumBadge = "Album";
    }
}