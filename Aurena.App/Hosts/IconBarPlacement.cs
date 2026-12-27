// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;

namespace Aurena;

// Where the editor icon bar sits inside the editor panel's ornament frame. The frame pads only its outer edges, and
// its ornament fills some of that padding, so the bar is given on the content side only the padding left showing.
internal static class IconBarPlacement
{
    // The bar keeps the collapsed strip's centring offset on its outer side whether open or collapsed, so opening
    // and closing the panel never shifts the icons sideways. Open, the content side gets the same offset plus the
    // part of the frame's padding the ornament (ornamentDepth deep) leaves showing on the outer side, so the
    // visible gap is the same either side of the bar.
    public static Thickness Margin(
        bool collapsed, bool onRight, Thickness framePadding, double collapsedWidth, double iconWidth, double ornamentDepth)
    {
        var offset = CollapsedCentringOffset(framePadding, collapsedWidth, iconWidth);
        var outerPadding = onRight ? framePadding.Right : framePadding.Left;
        var inner = collapsed ? 0.0 : offset + Math.Max(0.0, outerPadding - ornamentDepth);
        return onRight ? new Thickness(inner, 0, offset, 0) : new Thickness(offset, 0, inner, 0);
    }

    // The editor title is centred in its header, which spans only the content column beside the icon bar; this is
    // how far to shift it so it sits on the whole frame's centre line instead.
    public static double TitleOffset(double frameWidth, double headerCentreInFrame) => frameWidth / 2.0 - headerCentreInFrame;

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
