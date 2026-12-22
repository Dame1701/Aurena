// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Common;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Rendering;

namespace Aurena.Tests.UI;

// The transport's position bar draws itself rather than using a Slider template, and Avalonia hit-tests a
// drawn visual against the geometry it actually painted (CompositionDrawListVisual.HitTest falls back to
// the draw list unless the visual is ICustomHitTest). The bar paints a 4px track line and a 14px thumb, so
// click-to-seek only landed on that hairline — a click a few pixels above or below it fell through to the
// transport panel and nothing seeked. These pin the whole measured band as the seek target.
public class PlaybackProgressBarHitAreaTests
{
    private const double Width = 400;

    [Fact]
    public void PointAboveTheTrackLine_IsInsideTheSeekArea()
    {
        // Arrange — the bar as the transport lays it out.
        var bar = Arranged();

        // Act — near the top of the control, well clear of the thin drawn track.
        var hit = bar is ICustomHitTest custom && custom.HitTest(new Point(Width / 2, 1));

        // Assert
        Assert.True(hit);
    }

    [Fact]
    public void PointBelowTheTrackLine_IsInsideTheSeekArea()
    {
        var bar = Arranged();

        var hit = bar is ICustomHitTest custom && custom.HitTest(new Point(Width / 2, bar.Bounds.Height - 1));

        Assert.True(hit);
    }

    [Fact]
    public void PointOutsideTheControl_IsNotInsideTheSeekArea()
    {
        var bar = Arranged();

        var hit = bar is ICustomHitTest custom && custom.HitTest(new Point(Width / 2, bar.Bounds.Height + 4));

        Assert.False(hit);
    }

    // A hairline is a fiddly target whatever the hit test says, so the band the bar measures for itself is
    // pinned too — the click area is only as generous as the box it claims.
    [Fact]
    public void TheBar_MeasuresAComfortableClickBand()
    {
        var bar = Arranged();

        Assert.True(bar.Bounds.Height >= 24, $"Seek band was only {bar.Bounds.Height}px tall.");
    }

    private static Control Arranged()
    {
        Control bar = new PlaybackProgressBar();
        bar.Measure(new Size(Width, double.PositiveInfinity));
        bar.Arrange(new Rect(0, 0, Width, bar.DesiredSize.Height));
        return bar;
    }
}
