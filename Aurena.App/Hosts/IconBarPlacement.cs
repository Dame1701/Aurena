// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;

namespace Aurena;

// Where the editor icon bar sits inside the editor panel's ornament frame. The frame pads only its outer edges,
// so the bar would otherwise have the skin's padding on the window side and none on the content side.
internal static class IconBarPlacement
{
    // The bar keeps the collapsed strip's centring offset on its outer side whether open or collapsed, so opening
    // and closing the panel never shifts the icons sideways. Open, the content side gets the same offset plus the
    // frame's padding, which the frame only applies on the outer edge, so the bar is centred there too.
    public static Thickness Margin(
        bool collapsed, bool onRight, Thickness framePadding, double collapsedWidth, double iconWidth)
    {
        var offset = CollapsedCentringOffset(framePadding, collapsedWidth, iconWidth);
        var inner = collapsed ? 0.0 : offset + (onRight ? framePadding.Right : framePadding.Left);
        return onRight ? new Thickness(inner, 0, offset, 0) : new Thickness(offset, 0, inner, 0);
    }

    // Half the slack between the collapsed strip's inner width (the collapsed width less the frame's padding; the
    // frame's border is an overlay and reserves no layout, so it doesn't count) and the icon bar's own width.
    private static double CollapsedCentringOffset(Thickness framePadding, double collapsedWidth, double iconWidth)
    {
        if (iconWidth <= 0 || collapsedWidth <= 0)
        {
            return 0.0;
        }

        var padding = framePadding.Left + framePadding.Right;
        return Math.Max(0.0, (collapsedWidth - padding - iconWidth) / 2.0);
    }
}
