using Album.Plugin.Tracks;

namespace Audora.Tests.Album;

public class TrackItemsBuilderTests
{
    private sealed record FakeTrack(int Disc, string Name);

    private static int DiscOf(FakeTrack t) => t.Disc;

    [Fact]
    public void IsMultiDisc_TrueOnlyWhenMoreThanOnePositiveDiscNumber()
    {
        Assert.False(TrackItemsBuilder.IsMultiDisc(new[] { new FakeTrack(1, "a"), new FakeTrack(1, "b") }, DiscOf));
        Assert.True(TrackItemsBuilder.IsMultiDisc(new[] { new FakeTrack(1, "a"), new FakeTrack(2, "b") }, DiscOf));
    }

    [Fact]
    public void IsMultiDisc_IgnoresNonPositiveDiscNumbers()
    {
        // Disc 0 / unset must not count toward "multi-disc".
        var tracks = new[] { new FakeTrack(0, "a"), new FakeTrack(1, "b") };

        Assert.False(TrackItemsBuilder.IsMultiDisc(tracks, DiscOf));
    }

    [Fact]
    public void Build_SingleDisc_ReturnsTracksWithNoHeaders()
    {
        var tracks = new[] { new FakeTrack(1, "a"), new FakeTrack(1, "b") };

        var items = TrackItemsBuilder.Build(tracks, DiscOf);

        Assert.Equal(2, items.Count);
        Assert.All(items, i => Assert.IsType<FakeTrack>(i));
    }

    [Fact]
    public void Build_MultiDisc_InsertsHeaderBeforeEachDiscGroup()
    {
        var tracks = new[]
        {
            new FakeTrack(1, "a"),
            new FakeTrack(1, "b"),
            new FakeTrack(2, "c")
        };

        var items = TrackItemsBuilder.Build(tracks, DiscOf);

        // header, a, b, header, c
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
        var tracks = new[] { new FakeTrack(1, "a"), new FakeTrack(2, "b") };
        var items = TrackItemsBuilder.Build(tracks, DiscOf); // header, a, header, b

        Assert.Equal(1, TrackItemsBuilder.TrackIndexToItemIndex(items, 0));
        Assert.Equal(3, TrackItemsBuilder.TrackIndexToItemIndex(items, 1));
    }

    [Fact]
    public void TrackIndexToItemIndex_ReturnsMinusOneWhenOutOfRange()
    {
        var items = TrackItemsBuilder.Build(new[] { new FakeTrack(1, "a") }, DiscOf);

        Assert.Equal(-1, TrackItemsBuilder.TrackIndexToItemIndex(items, 5));
    }

    [Fact]
    public void ItemIndexToTrackIndex_MapsBackSkippingHeaders()
    {
        var tracks = new[] { new FakeTrack(1, "a"), new FakeTrack(2, "b") };
        var items = TrackItemsBuilder.Build(tracks, DiscOf); // header, a, header, b

        Assert.Equal(0, TrackItemsBuilder.ItemIndexToTrackIndex(items, 1));
        Assert.Equal(1, TrackItemsBuilder.ItemIndexToTrackIndex(items, 3));
    }

    [Fact]
    public void ItemIndexToTrackIndex_ReturnsMinusOneForHeaderOrOutOfRange()
    {
        var tracks = new[] { new FakeTrack(1, "a"), new FakeTrack(2, "b") };
        var items = TrackItemsBuilder.Build(tracks, DiscOf); // header at 0 and 2

        Assert.Equal(-1, TrackItemsBuilder.ItemIndexToTrackIndex(items, 0));
        Assert.Equal(-1, TrackItemsBuilder.ItemIndexToTrackIndex(items, -1));
        Assert.Equal(-1, TrackItemsBuilder.ItemIndexToTrackIndex(items, 99));
    }

    [Fact]
    public void TrackIndexRoundTrip_IsStableAcrossHeaders()
    {
        var tracks = new[]
        {
            new FakeTrack(1, "a"),
            new FakeTrack(1, "b"),
            new FakeTrack(2, "c"),
            new FakeTrack(2, "d")
        };
        var items = TrackItemsBuilder.Build(tracks, DiscOf);

        for (var trackIndex = 0; trackIndex < tracks.Length; trackIndex++)
        {
            var itemIndex = TrackItemsBuilder.TrackIndexToItemIndex(items, trackIndex);
            Assert.Equal(trackIndex, TrackItemsBuilder.ItemIndexToTrackIndex(items, itemIndex));
        }
    }
}
