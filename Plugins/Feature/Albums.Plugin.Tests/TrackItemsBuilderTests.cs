// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Albums.Plugin.Tracks;

namespace Albums.Plugin.Tests;

public class TrackItemsBuilderTests
{
    [Fact]
    public void IsMultiDisc_TrueOnlyWhenMoreThanOnePositiveDiscNumber()
    {
        // Act & Assert
        Assert.False(TrackItemsBuilder.IsMultiDisc(new[]
        {
            new FakeTrack(1, "a"),
            new FakeTrack(1, "b")
        }, DiscOf));
        Assert.True(TrackItemsBuilder.IsMultiDisc(new[]
        {
            new FakeTrack(1, "a"),
            new FakeTrack(2, "b")
        }, DiscOf));
    }

    [Fact]
    public void IsMultiDisc_IgnoresNonPositiveDiscNumbers()
    {
        // Arrange — disc 0 / unset must not count toward "multi-disc".
        var tracks = new[]
        {
            new FakeTrack(0, "a"),
            new FakeTrack(1, "b")
        };

        // Act & Assert
        Assert.False(TrackItemsBuilder.IsMultiDisc(tracks, DiscOf));
    }

    [Fact]
    public void Build_SingleDisc_ReturnsTracksWithNoHeaders()
    {
        // Arrange
        var tracks = new[]
        {
            new FakeTrack(1, "a"),
            new FakeTrack(1, "b")
        };

        // Act
        var items = TrackItemsBuilder.Build(tracks, DiscOf);

        // Assert
        Assert.Equal(2, items.Count);
        Assert.All(items, i => Assert.IsType<FakeTrack>(i));
    }

    [Fact]
    public void Build_MultiDisc_InsertsHeaderBeforeEachDiscGroup()
    {
        // Arrange
        var tracks = new[]
        {
            new FakeTrack(1, "a"),
            new FakeTrack(1, "b"),
            new FakeTrack(2, "c")
        };

        // Act
        var items = TrackItemsBuilder.Build(tracks, DiscOf);

        // Assert — header, a, b, header, c
        Assert.Equal(5, items.Count);
        Assert.IsType<DiscGroupHeaderViewModel>(items[0]);
        Assert.IsType<FakeTrack>(items[1]);
        Assert.IsType<FakeTrack>(items[2]);
        Assert.IsType<DiscGroupHeaderViewModel>(items[3]);
        Assert.IsType<FakeTrack>(items[4]);
    }

    [Fact]
    public void TrackIndexToItemIndex_SkipsHeaders()
    {
        // Arrange
        var tracks = new[]
        {
            new FakeTrack(1, "a"),
            new FakeTrack(2, "b")
        };
        var items = TrackItemsBuilder.Build(tracks, DiscOf); // header, a, header, b

        // Act & Assert
        Assert.Equal(1, TrackItemsBuilder.TrackIndexToItemIndex(items, 0));
        Assert.Equal(3, TrackItemsBuilder.TrackIndexToItemIndex(items, 1));
    }

    [Fact]
    public void TrackIndexToItemIndex_ReturnsMinusOneWhenOutOfRange()
    {
        // Arrange
        var items = TrackItemsBuilder.Build(new[]
        {
            new FakeTrack(1, "a")
        }, DiscOf);

        // Act & Assert
        Assert.Equal(-1, TrackItemsBuilder.TrackIndexToItemIndex(items, 5));
    }

    [Fact]
    public void ItemIndexToTrackIndex_MapsBackSkippingHeaders()
    {
        // Arrange
        var tracks = new[]
        {
            new FakeTrack(1, "a"),
            new FakeTrack(2, "b")
        };
        var items = TrackItemsBuilder.Build(tracks, DiscOf); // header, a, header, b

        // Act & Assert
        Assert.Equal(0, TrackItemsBuilder.ItemIndexToTrackIndex(items, 1));
        Assert.Equal(1, TrackItemsBuilder.ItemIndexToTrackIndex(items, 3));
    }

    [Fact]
    public void ItemIndexToTrackIndex_ReturnsMinusOneForHeaderOrOutOfRange()
    {
        // Arrange
        var tracks = new[]
        {
            new FakeTrack(1, "a"),
            new FakeTrack(2, "b")
        };
        var items = TrackItemsBuilder.Build(tracks, DiscOf); // header at 0 and 2

        // Act & Assert
        Assert.Equal(-1, TrackItemsBuilder.ItemIndexToTrackIndex(items, 0));
        Assert.Equal(-1, TrackItemsBuilder.ItemIndexToTrackIndex(items, -1));
        Assert.Equal(-1, TrackItemsBuilder.ItemIndexToTrackIndex(items, 99));
    }

    [Fact]
    public void TrackIndexRoundTrip_IsStableAcrossHeaders()
    {
        // Arrange
        var tracks = new[]
        {
            new FakeTrack(1, "a"),
            new FakeTrack(1, "b"),
            new FakeTrack(2, "c"),
            new FakeTrack(2, "d")
        };
        var items = TrackItemsBuilder.Build(tracks, DiscOf);

        // Act & Assert
        for (var trackIndex = 0; trackIndex < tracks.Length; trackIndex++)
        {
            var itemIndex = TrackItemsBuilder.TrackIndexToItemIndex(items, trackIndex);
            Assert.Equal(trackIndex, TrackItemsBuilder.ItemIndexToTrackIndex(items, itemIndex));
        }
    }

    private static int DiscOf(FakeTrack t)
        => t.Disc;

    private sealed record FakeTrack(int Disc, string Name);
}