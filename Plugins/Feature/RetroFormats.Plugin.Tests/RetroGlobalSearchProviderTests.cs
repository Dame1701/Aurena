using Aurena.Core.TypedIds;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Events;
using RetroFormats.Plugin.Search;

namespace RetroFormats.Plugin.Tests;

// The retro provider maps the library's raw collection + subsong hits into the host's unified
// GlobalSearchResults. These tests pin that mapping: a collection hit opens the collection with no focused
// track; a subsong hit opens its collection focused on the track, badged with the chiptune format and
// disambiguated by subsong number.
public sealed class RetroGlobalSearchProviderTests
{
    [Fact]
    public void Map_collection_hit_opens_the_collection_with_no_focused_track()
    {
        // Arrange
        var collection = Summary("Maniac_Mansion");
        var results = new RetroSearchResults([collection], []);

        // Act
        var mapped = RetroGlobalSearchProvider.Map(results);

        // Assert
        var result = Assert.Single(mapped);
        Assert.Equal("Maniac Mansion", result.Title);
        Assert.Equal(TestData.CollectionBadge, result.Format);
        Assert.Equal((Guid)collection.Id, result.CollectionId);
        Assert.Null(result.FocusTrackId);
        // A coverless collection tile falls back to the retro tab's identity glyph.
        Assert.Equal("Cpu", result.FallbackIcon);
    }

    [Fact]
    public void Map_subsong_hit_opens_its_collection_focused_on_the_track_with_the_format_badge()
    {
        // Arrange
        var collection = Summary("Hubbard");
        var trackResult = TrackResult(collection, "Commando", "sid");
        var results = new RetroSearchResults([], [trackResult]);

        // Act
        var mapped = RetroGlobalSearchProvider.Map(results);

        // Assert
        var result = Assert.Single(mapped);
        Assert.Equal("Commando (1)", result.Title);
        Assert.Equal("Hubbard", result.Subtitle);
        Assert.Equal("SID", result.Format);
        Assert.Equal((Guid)collection.Id, result.CollectionId);
        Assert.Equal(trackResult.Track.Id, result.FocusTrackId);
    }

    [Fact]
    public void Map_derives_the_format_badge_from_the_file_extension_upper_cased()
    {
        // Arrange
        var track = TrackResult(Summary("Follin"), "Chronos", "ay");

        // Act
        var mapped = RetroGlobalSearchProvider.Map(new RetroSearchResults([], [track]));

        // Assert
        var result = Assert.Single(mapped);
        Assert.Equal("AY", result.Format);
    }

    [Fact]
    public void Map_returns_collection_hits_before_track_hits()
    {
        // Arrange
        var collection = Summary("Hubbard");
        var results = new RetroSearchResults([collection], [TrackResult(collection, "Commando", "sid")]);

        // Act
        var mapped = RetroGlobalSearchProvider.Map(results);

        // Assert
        Assert.Equal(2, mapped.Count);
        Assert.Null(mapped[0].FocusTrackId);
        Assert.NotNull(mapped[1].FocusTrackId);
    }

    [Fact]
    public void Map_returns_empty_when_there_are_no_hits()
    {
        // Arrange
        var results = new RetroSearchResults([], []);

        // Act
        var mapped = RetroGlobalSearchProvider.Map(results);

        // Assert
        Assert.Empty(mapped);
    }

    private static RetroCollectionSummary Summary(string name)
        => new(RetroCollectionId.Generate(), name, null, null, null, string.Empty, null, 3);

    private static RetroTrackSearchResult TrackResult(
        RetroCollectionSummary collection, string trackName, string extension)
    {
        var track = new RetroTrack($"{trackName}.{extension}")
        {
            Id = TrackId.Generate(),
            Name = trackName
        };
        return new RetroTrackSearchResult(RetroTrackSnapshot.From(track), collection);
    }

    private static class TestData
    {
        public const string CollectionBadge = "Retro";
    }
}
