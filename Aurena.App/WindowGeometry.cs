// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;

namespace Aurena;

// Converting a window's size (device-independent units) into the coordinate space its Position lives in.
//
// The trap this exists to stop is that Avalonia has *two* scale factors and they are not the same number:
//
//   RenderScaling  — physical pixels per DIP in the backing store. 2.0 on a Retina display.
//   DesktopScaling — desktop-coordinate units per DIP, which is what Window.Position is expressed in.
//
// On Windows they agree, so either works and the mistake hides. On macOS they never do: the native
// backend returns `DesktopScaling => 1.0` unconditionally, because macOS places windows in points and
// keeps Retina scaling inside the backing store. Scaling a size by RenderScaling and then adding it to a
// Position therefore doubles every offset on a Retina Mac — which put the shutdown splash near the
// bottom-right corner of the shell instead of its centre.
//
// Avalonia's own WindowStartupLocation.CenterOwner uses DesktopScaling for exactly this calculation; this
// is that rule, named and testable.
internal static class WindowGeometry
{
    /// <summary>
    ///     A window size in device-independent units, expressed in the desktop coordinate space that
    ///     <see cref="Avalonia.Controls.Window.Position" /> uses.
    /// </summary>
    internal static PixelSize ToDesktopSize(Size size, double desktopScaling)
        => PixelSize.FromSize(size, desktopScaling);

    /// <summary>
    ///     The position at which a child of <paramref name="childSize" /> sits centred over an owner of
    ///     <paramref name="ownerSize" /> whose frame starts at <paramref name="ownerPosition" />. Both sizes
    ///     are device-independent; <paramref name="desktopScaling" /> must be the owner's
    ///     <c>DesktopScaling</c>, never its <c>RenderScaling</c> — see the note on this class.
    /// </summary>
    internal static PixelPoint CentreChildOnOwner(
        PixelPoint ownerPosition, Size ownerSize, Size childSize, double desktopScaling)
    {
        var owner = ToDesktopSize(ownerSize, desktopScaling);
        var child = ToDesktopSize(childSize, desktopScaling);

        return new PixelPoint(
            ownerPosition.X + ((owner.Width - child.Width) / 2),
            ownerPosition.Y + ((owner.Height - child.Height) / 2));
    }
}
