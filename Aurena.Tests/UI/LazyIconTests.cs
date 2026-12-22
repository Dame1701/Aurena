// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Common;
using Avalonia.Controls;
using Avalonia.Media;

namespace Aurena.Tests.UI;

// The lazy fingerprint-result icons (tick / warning / cross in the album track editor) attach their tooltip
// to the icon control. The glyph is a Path whose only hit-testable region is its ink, so without a hit-testable
// background the tooltip only fires over the exact strokes and reads as "no tooltip". These guard that a
// LazyIcon is hoverable across its whole footprint and that its Tip flows to the ToolTip attached property.
public sealed class LazyIconTests
{
    [Fact]
    public void A_lazy_icon_has_a_hit_testable_background_so_its_whole_footprint_shows_the_tooltip()
    {
        var icon = new LazyIcon();

        Assert.Equal(Brushes.Transparent, icon.Background);
    }

    [Fact]
    public void Setting_Tip_propagates_to_the_tooltip_attached_property()
    {
        var icon = new LazyIcon
        {
            Tip = "Identified with 95% confidence"
        };

        Assert.Equal("Identified with 95% confidence", ToolTip.GetTip(icon));
    }
}