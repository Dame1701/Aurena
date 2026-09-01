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

    [Fact]
    public void MoveTo_InsertBefore_PlacesTrackAboveTarget()
    {
        // Arrange
        var a = Track(1, 1);
        var b = Track(1, 2);
        var c = Track(1, 3);
        var (tracks, reorder) = Build(a, b, c);

        // Act — drag the last track onto the top half of the first
        var moved = reorder.MoveTo(c, a, true);

        // Assert
        Assert.True(moved);
        Assert.Equal([c, a, b], tracks);
    }

    [Fact]
    public void MoveTo_DownwardsInsertAfter_AccountsForTheGapTheTrackLeaves()
    {
        // Arrange
        var a = Track(1, 1);
        var b = Track(1, 2);
        var c = Track(1, 3);
        var (tracks, reorder) = Build(a, b, c);

        // Act — drag the first track onto the bottom half of the second. Taking the target's index as
        // the destination would land it past c, because removing a shifts everything below it up one.
        var moved = reorder.MoveTo(a, b, false);

        // Assert
        Assert.True(moved);
        Assert.Equal([b, a, c], tracks);
    }

    [Fact]
    public void MoveTo_OntoItself_IsNoOp()
    {
        // Arrange
        var a = Track(1, 1);
        var b = Track(1, 2);
        var (tracks, reorder) = Build(a, b);

        // Act
        var moved = reorder.MoveTo(b, b, true);

        // Assert
        Assert.False(moved);
        Assert.Equal([a, b], tracks);
    }

    [Fact]
    public void MoveTo_WhereTheTrackAlreadySits_IsNoOp()
    {
        // Arrange
        var a = Track(1, 1);
        var b = Track(1, 2);
        var (tracks, reorder) = Build(a, b);

        // Act — a is already immediately before b
        var moved = reorder.MoveTo(a, b, true);

        // Assert
        Assert.False(moved);
        Assert.Equal([a, b], tracks);
    }

    [Fact]
    public void MoveTo_AcrossADiscBoundary_AdoptsTheTargetDisc()
    {
        // Arrange
        var d1t1 = Track(1, 1);
        var d1t2 = Track(1, 2);
        var d2t1 = Track(2, 1);
        var (tracks, reorder) = Build(d1t1, d1t2, d2t1);

        // Act — drag the last track of disc 1 below the first track of disc 2
        var moved = reorder.MoveTo(d1t2, d2t1, false);

        // Assert
        Assert.True(moved);
        Assert.Equal([d1t1, d2t1, d1t2], tracks);
        Assert.Equal("2", d1t2.EditDiscNumber);
    }

    [Fact]
    public void Renumber_RestartsOnTheEditedDiscBoundary_NotTheSavedOne()
    {
        // Arrange — two saved disc-1 tracks, the second of which has been dragged onto disc 2 (which is
        // what the list is grouped by, so it is what the numbering has to follow).
        var d1t1 = Track(1, 1);
        var movedToDisc2 = Track(1, 2);
        movedToDisc2.EditDiscNumber = "2";
        var tracks = new ObservableCollection<TrackViewModel>([d1t1, movedToDisc2]);
        var reorder = new TrackReorderController(
            tracks, vm => int.TryParse(vm.EditDiscNumber, out var d) ? d : vm.Track.DiscNumber);

        // Act
        reorder.Renumber();

        // Assert
        Assert.Equal("1", d1t1.EditIndex);
        Assert.Equal("1", movedToDisc2.EditIndex);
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