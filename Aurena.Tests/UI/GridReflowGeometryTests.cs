// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Common;
using Avalonia;

namespace Aurena.Tests.UI;

/// <summary>
///     The transform a collection tile wears for the first frame of a grid reflow: whatever slot the
///     repeater has just put it in, it must be drawn in the one it came from, or the glide starts from
///     somewhere the tile has never been.
/// </summary>
public class GridReflowGeometryTests
{
    [Fact]
    public void InverseOf_DrawsTheNewSlotExactlyOverTheOldOne()
    {
        // Four columns of 250 becoming five of 200: the tile both shrinks and moves up a row.
        var from = new Rect(750, 300, 250, 290);
        var to = new Rect(800, 0, 200, 240);

        var transform = GridReflowGeometry.InverseOf(from, to).Value;

        Assert.Equal(from.TopLeft, Drawn(to, new Point(0, 0), transform));
        Assert.Equal(from.BottomRight, Drawn(to, new Point(to.Width, to.Height), transform));
    }

    [Fact]
    public void InverseOf_IsIdentityWhenTheSlotDidNotMove()
    {
        var slot = new Rect(200, 100, 200, 240);

        Assert.True(GridReflowGeometry.InverseOf(slot, slot).IsIdentity);
    }

    [Fact]
    public void DrawnAs_IsTheSlotItselfWhenNoGlideIsInFlight()
    {
        var slot = new Rect(200, 100, 200, 240);

        Assert.Equal(slot, GridReflowGeometry.DrawnAs(slot, Matrix.Identity));
    }

    [Fact]
    public void DrawnAs_ReportsWhereAGlidingTileIsActuallyBeingDrawn()
    {
        var slot = new Rect(400, 0, 200, 240);
        var midGlide = Matrix.CreateScale(1.5, 1.25) * Matrix.CreateTranslation(-200, 40);

        Assert.Equal(new Rect(200, 40, 300, 300), GridReflowGeometry.DrawnAs(slot, midGlide));
    }

    [Fact]
    public void InterruptedGlide_RestartedFromTheDrawnRect_PaintsTheTileWhereItAlreadyWas()
    {
        // A tile part-way through a glide out of a slot twice the size of the one it now sits in — the
        // state a window resize leaves it in when it crosses a second column boundary mid-glide.
        var interruptedSlot = new Rect(500, 260, 200, 240);
        var inFlight = GridReflowGeometry.InverseOf(new Rect(0, 0, 400, 480), interruptedSlot).Value;
        var drawn = GridReflowGeometry.DrawnAs(interruptedSlot, inFlight);

        var newSlot = new Rect(800, 0, 200, 240);
        var restarted = GridReflowGeometry.InverseOf(drawn, newSlot).Value;

        // The first frame of the second glide paints the tile exactly where the first glide had it, so the
        // restart is invisible. Starting from `interruptedSlot` instead would jump it there first.
        Assert.Equal(drawn, GridReflowGeometry.DrawnAs(newSlot, restarted));
    }

    // Where a point of the tile's own content ends up on screen: the render transform maps it within the
    // slot the layout arranged, so the slot's own position is added back on.
    private static Point Drawn(Rect slot, Point point, Matrix transform)
        => slot.TopLeft + (point * transform);
}
