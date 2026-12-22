// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Input;

namespace Aurena.Tests.UI;

// The arithmetic behind a reorder drag: which row the pointer is over, which side of it, and how far every
// row has to move to open the space. Each of these has been a live bug — a gap that opened and closed under
// a resting pointer, a row that landed one place too far, a header treated as a position of its own — so
// they are pinned here, away from the controls that make them hard to reach.
public class ListReorderGeometryTests
{
    private const double RowHeight = 40;
    private const int NoGap = -1;

    // ── Which row, and which side ────────────────────────────────────────────

    [Fact]
    public void Resolve_AboveAMidpoint_InsertsBefore()
    {
        // Arrange
        var rows = Rows(3);

        // Act — a third of the way into the second row
        var position = ListReorderGeometry.Resolve(rows, 53, NoGap);

        // Assert
        Assert.Equal(new ReorderPosition(1, true), position);
    }

    [Fact]
    public void Resolve_BelowAMidpoint_InsertsAfter()
    {
        // Arrange
        var rows = Rows(3);

        // Act — two thirds of the way into the second row
        var position = ListReorderGeometry.Resolve(rows, 67, NoGap);

        // Assert
        Assert.Equal(new ReorderPosition(1, false), position);
    }

    [Fact]
    public void Resolve_OffTheEnds_IsNoAnswerRatherThanTheNearestRow()
    {
        // Arrange — the caller keeps showing the position it had, so "no answer" must not read as "row 0".
        var rows = Rows(3);

        // Act
        var above = ListReorderGeometry.Resolve(rows, -10, NoGap);
        var below = ListReorderGeometry.Resolve(rows, 500, NoGap);

        // Assert
        Assert.Null(above);
        Assert.Null(below);
    }

    [Fact]
    public void Resolve_RowsNeedNotBeUniformHeight()
    {
        // Arrange — a group header is shorter than the tracks under it
        List<ReorderRow> rows =
        [
            new(0, 0, 20),
            new(1, 20, RowHeight),
            new(2, 60, RowHeight)
        ];

        // Act — inside the first track, past its midpoint
        var position = ListReorderGeometry.Resolve(rows, 45, NoGap);

        // Assert
        Assert.Equal(new ReorderPosition(1, false), position);
    }

    // ── Hysteresis around the midpoint ───────────────────────────────────────

    [Fact]
    public void Resolve_JustPastTheMidpoint_HoldsTheAnswerItIsAlreadyShowing()
    {
        // Arrange — row 1 spans 40..80, so its midpoint is 60 and the dead zone reaches to 66.
        var rows = Rows(3);

        // Act — the pointer has drifted 3px past the midpoint while "before row 1" is on screen
        var position = ListReorderGeometry.Resolve(rows, 63, currentGap: 1);

        // Assert — still before row 1: a resting pointer must not flip the answer, because every flip is a
        // space opening or closing.
        Assert.Equal(new ReorderPosition(1, true), position);
    }

    [Fact]
    public void Resolve_DecisivelyPastTheMidpoint_Flips()
    {
        // Arrange
        var rows = Rows(3);

        // Act — 7px past the midpoint, beyond the dead zone
        var position = ListReorderGeometry.Resolve(rows, 67, currentGap: 1);

        // Assert
        Assert.Equal(new ReorderPosition(1, false), position);
    }

    [Fact]
    public void Resolve_HysteresisHoldsInTheOtherDirectionToo()
    {
        // Arrange — showing "after row 1" (gap 2); coming back up must clear the midpoint by the dead zone.
        var rows = Rows(3);

        // Act
        var stillAfter = ListReorderGeometry.Resolve(rows, 57, currentGap: 2);
        var nowBefore = ListReorderGeometry.Resolve(rows, 53, currentGap: 2);

        // Assert
        Assert.Equal(new ReorderPosition(1, false), stillAfter);
        Assert.Equal(new ReorderPosition(1, true), nowBefore);
    }

    // ── Rows that are not positions of their own ─────────────────────────────

    [Fact]
    public void Resolve_OverAGroupHeader_TargetsTheRowItHeads()
    {
        // Arrange — a disc header at index 1, its first track at 2
        List<ReorderRow> rows =
        [
            new(0, 0, RowHeight),
            new(1, 40, RowHeight, CanDrop: false),
            new(2, 80, RowHeight)
        ];

        // Act — anywhere in the header, either half
        var top = ListReorderGeometry.Resolve(rows, 45, NoGap);
        var bottom = ListReorderGeometry.Resolve(rows, 75, NoGap);

        // Assert — the start of the group it heads, not a position of its own
        Assert.Equal(new ReorderPosition(2, true), top);
        Assert.Equal(new ReorderPosition(2, true), bottom);
    }

    [Fact]
    public void Resolve_OverATrailingUndroppableRow_FallsBackToTheLastRealRow()
    {
        // Arrange — nothing follows the header, so there is no group for it to head
        List<ReorderRow> rows =
        [
            new(0, 0, RowHeight),
            new(1, 40, RowHeight, CanDrop: false)
        ];

        // Act
        var position = ListReorderGeometry.Resolve(rows, 60, NoGap);

        // Assert
        Assert.Equal(new ReorderPosition(0, false), position);
    }

    // ── Gap arithmetic ───────────────────────────────────────────────────────

    [Theory]
    [InlineData(2, true, 2)]
    [InlineData(2, false, 3)]
    public void Gap_IsTheIndexTheRowWouldBeInsertedBefore(int index, bool insertBefore, int expected)
    {
        Assert.Equal(expected, new ReorderPosition(index, insertBefore).Gap);
    }

    // ── How far each row moves ───────────────────────────────────────────────

    [Fact]
    public void RowOffset_RowsBetweenTheDragAndTheGap_StepAsideByOneRow()
    {
        // Arrange — dragging row 0 down to sit after row 2 (gap 3)

        // Act & Assert — the rows jumped move up into the space being vacated
        Assert.Equal(-RowHeight, ListReorderGeometry.RowOffset(1, 0, 3, RowHeight));
        Assert.Equal(-RowHeight, ListReorderGeometry.RowOffset(2, 0, 3, RowHeight));

        // ...and nothing beyond the gap moves at all
        Assert.Equal(0, ListReorderGeometry.RowOffset(3, 0, 3, RowHeight));
    }

    [Fact]
    public void RowOffset_DraggingUpwards_PushesTheRowsBelowDown()
    {
        // Arrange — dragging row 3 up to sit before row 1 (gap 1)

        // Act & Assert
        Assert.Equal(RowHeight, ListReorderGeometry.RowOffset(1, 3, 1, RowHeight));
        Assert.Equal(RowHeight, ListReorderGeometry.RowOffset(2, 3, 1, RowHeight));
        Assert.Equal(0, ListReorderGeometry.RowOffset(0, 3, 1, RowHeight));
    }

    [Fact]
    public void RowOffset_WithTheGapWhereTheRowAlreadyIs_NothingMoves()
    {
        // Arrange — gap 1 and gap 2 both mean "row 1 stays put"

        // Act & Assert
        foreach (var gap in (int[])[1, 2])
        {
            Assert.Equal(0, ListReorderGeometry.RowOffset(0, 1, gap, RowHeight));
            Assert.Equal(0, ListReorderGeometry.RowOffset(1, 1, gap, RowHeight));
            Assert.Equal(0, ListReorderGeometry.RowOffset(2, 1, gap, RowHeight));
        }
    }

    [Fact]
    public void DraggedOffset_IsTheCombinedHeightOfTheRowsJumped()
    {
        // Arrange — rows of differing heights, so a row count would give the wrong answer
        List<ReorderRow> rows =
        [
            new(0, 0, 40),
            new(1, 40, 20),
            new(2, 60, 30),
            new(3, 90, 40)
        ];

        // Act — drag row 0 down to sit after row 2
        var offset = ListReorderGeometry.DraggedOffset(rows, 0, 3);

        // Assert — it travels exactly what rows 1 and 2 give up between them
        Assert.Equal(50, offset);
    }

    [Fact]
    public void DraggedOffset_DraggingUpwards_IsNegative()
    {
        // Arrange
        List<ReorderRow> rows =
        [
            new(0, 0, 40),
            new(1, 40, 20),
            new(2, 60, 30)
        ];

        // Act — drag row 2 up to the top
        var offset = ListReorderGeometry.DraggedOffset(rows, 2, 0);

        // Assert
        Assert.Equal(-60, offset);
    }

    [Fact]
    public void DraggedOffset_StayingPut_IsZero()
    {
        // Arrange
        var rows = Rows(3);

        // Act & Assert — both gaps that mean "no move"
        Assert.Equal(0, ListReorderGeometry.DraggedOffset(rows, 1, 1));
        Assert.Equal(0, ListReorderGeometry.DraggedOffset(rows, 1, 2));
    }

    private static List<ReorderRow> Rows(int count)
        => [.. Enumerable.Range(0, count).Select(i => new ReorderRow(i, i * RowHeight, RowHeight))];
}