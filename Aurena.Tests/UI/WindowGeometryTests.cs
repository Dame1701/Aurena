// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;

namespace Aurena.Tests.UI;

// Centring one window over another, and the scale factor that has to be used to do it.
//
// Window.Position is in desktop coordinates, so a size in device-independent units has to be converted
// with DesktopScaling. Using RenderScaling instead passes unnoticed on Windows, where the two agree, and
// breaks on every Retina Mac, where Avalonia's macOS backend reports DesktopScaling as 1.0 however high
// RenderScaling goes.
public class WindowGeometryTests
{
    // A 1400x900 shell at (100, 120) on a Retina Mac: DesktopScaling is 1.0 there, whatever the display's
    // backing-store factor. A 400x200 splash should land 500 across and 350 down from the shell's corner.
    [Fact]
    public void Centres_a_child_over_its_owner_in_desktop_coordinates()
    {
        var position = WindowGeometry.CentreChildOnOwner(
            new PixelPoint(100, 120),
            new Size(1400, 900),
            new Size(400, 200),
            desktopScaling: 1.0);

        Assert.Equal(new PixelPoint(600, 470), position);
    }

    // The regression. Passing RenderScaling (2.0 on Retina) where DesktopScaling belongs doubles both
    // footprints, so the offset doubles too and the child lands at the owner's bottom-right rather than
    // its middle — 1000 across instead of 500, which for a 1400-wide shell is very nearly the far edge.
    // Pinned so the difference between the two scale factors stays visible rather than becoming folklore.
    [Fact]
    public void Doubling_the_scale_doubles_the_offset_which_is_why_render_scaling_is_the_wrong_one()
    {
        var owner = new PixelPoint(100, 120);
        var ownerSize = new Size(1400, 900);
        var childSize = new Size(400, 200);

        var correct = WindowGeometry.CentreChildOnOwner(owner, ownerSize, childSize, desktopScaling: 1.0);
        var wrong = WindowGeometry.CentreChildOnOwner(owner, ownerSize, childSize, desktopScaling: 2.0);

        Assert.Equal(500, correct.X - owner.X);
        Assert.Equal(1000, wrong.X - owner.X);
        Assert.Equal(700, wrong.Y - owner.Y);
    }

    // An owner smaller than the child (a shell dragged down to less than the splash) yields a negative
    // offset rather than being clamped — the caller's screen constraint is what keeps a window reachable,
    // and quietly pinning to zero here would hide that from it.
    [Fact]
    public void Allows_a_negative_offset_when_the_child_is_larger_than_its_owner()
    {
        var position = WindowGeometry.CentreChildOnOwner(
            new PixelPoint(300, 300),
            new Size(200, 100),
            new Size(400, 200),
            desktopScaling: 1.0);

        Assert.Equal(new PixelPoint(200, 250), position);
    }

    [Fact]
    public void Converts_a_device_independent_size_into_desktop_units()
    {
        Assert.Equal(new PixelSize(1400, 900), WindowGeometry.ToDesktopSize(new Size(1400, 900), 1.0));
        Assert.Equal(new PixelSize(2800, 1800), WindowGeometry.ToDesktopSize(new Size(1400, 900), 2.0));
    }
}
