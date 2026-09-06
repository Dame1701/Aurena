// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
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

    // Where a point of the tile's own content ends up on screen: the render transform maps it within the
    // slot the layout arranged, so the slot's own position is added back on.
    private static Point Drawn(Rect slot, Point point, Matrix transform)
        => slot.TopLeft + (point * transform);
}
