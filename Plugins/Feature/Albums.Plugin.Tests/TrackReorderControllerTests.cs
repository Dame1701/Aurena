// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;
using Albums.Plugin.Data.Models;
using Albums.Plugin.Tracks;

namespace Albums.Plugin.Tests;

public class TrackReorderControllerTests
{
    [Fact]
    public void MoveUp_SwapsWithPrevious_AndReportsMoved()
    {
        // Arrange
        var a = Track(1, 1);
        var b = Track(1, 2);
        var (tracks, reorder) = Build(a, b);

        // Act
        var moved = reorder.MoveUp(b);

        // Assert
        Assert.True(moved);
        Assert.Equal([b, a], tracks);
    }

    [Fact]
    public void MoveUp_AtTop_IsNoOp()
    {
        // Arrange
        var a = Track(1, 1);
        var b = Track(1, 2);
        var (tracks, reorder) = Build(a, b);

        // Act
        var moved = reorder.MoveUp(a);

        // Assert
        Assert.False(moved);
        Assert.Equal([a, b], tracks);
    }

    [Fact]
    public void MoveDown_AtBottom_IsNoOp()
    {
        // Arrange
        var a = Track(1, 1);
        var b = Track(1, 2);
        var (tracks, reorder) = Build(a, b);

        // Act
        var moved = reorder.MoveDown(b);

        // Assert
        Assert.False(moved);
        Assert.Equal([a, b], tracks);
    }

    [Fact]
    public void UpdateMoveability_SetsEndsAndMiddle()
    {
        // Arrange
        var a = Track(1, 1);
        var b = Track(1, 2);
        var c = Track(1, 3);
        var (_, reorder) = Build(a, b, c);

        // Act
        reorder.UpdateMoveability();

        // Assert
        Assert.False(a.CanMoveUp);
        Assert.True(a.CanMoveDown);
        Assert.True(b.CanMoveUp);
        Assert.True(b.CanMoveDown);
        Assert.True(c.CanMoveUp);
        Assert.False(c.CanMoveDown);
    }

    [Fact]
    public void Resort_OrdersByDiscThenEditIndex()
    {
        // Arrange — start scrambled across two discs
        var d2t1 = Track(2, 1);
        var d1t2 = Track(1, 2);
        var d1t1 = Track(1, 1);
        var (tracks, reorder) = Build(d2t1, d1t2, d1t1);

        // Act
        reorder.Resort();

        // Assert
        Assert.Equal([d1t1, d1t2, d2t1], tracks);
    }

    [Fact]
    public void Renumber_SingleDisc_IsSequentialFromOne()
    {
        // Arrange
        var a = Track(1, 5);
        var b = Track(1, 9);
        var c = Track(1, 12);
        var (_, reorder) = Build(a, b, c);

        // Act
        reorder.Renumber();

        // Assert
        Assert.Equal("1", a.EditIndex);
        Assert.Equal("2", b.EditIndex);
        Assert.Equal("3", c.EditIndex);
    }

    [Fact]
    public void Renumber_MultiDisc_RestartsPerDisc()
    {
        // Arrange
        var d1a = Track(1, 1);
        var d1b = Track(1, 2);
        var d2a = Track(2, 1);
        var (_, reorder) = Build(d1a, d1b, d2a);

        // Act
        reorder.Renumber();

        // Assert
        Assert.Equal("1", d1a.EditIndex);
        Assert.Equal("2", d1b.EditIndex);
        Assert.Equal("1", d2a.EditIndex);
    }

    private static TrackViewModel Track(int disc, int index)
        => new(new AlbumTrack($"d{disc}t{index}.flac")
        {
            DiscNumber = disc,
            Index = index
        });

    private static (ObservableCollection<TrackViewModel> tracks, TrackReorderController reorder) Build(
        params TrackViewModel[] items)
    {
        var tracks = new ObservableCollection<TrackViewModel>(items);
        return (tracks, new TrackReorderController(tracks, vm => vm.Track.DiscNumber));
    }
}