// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;

namespace Aurena.Tests.UI;

// The editor icon bar must sit centred between the window edge and the editor content. The skin's ornament frame
// pads only the panel's outer edges, so the bar gets that padding on the window side for free and has to be given
// the same again on the content side.
public sealed class IconBarPlacementTests
{
    private static readonly Thickness SkinPadding = new(11);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OpeningAndClosing_LeavesTheIconsWhereTheyAre(bool onRight)
    {
        var open = IconBarPlacement.Margin(false, onRight, SkinPadding, 88, 62);
        var collapsed = IconBarPlacement.Margin(true, onRight, SkinPadding, 88, 62);

        Assert.Equal(onRight ? collapsed.Right : collapsed.Left, onRight ? open.Right : open.Left);
    }

    [Fact]
    public void OpenOnTheLeft_MatchesTheFramePaddingOnTheContentSide()
    {
        // 2 spare either side of the 62-wide bar in the 88 strip, plus the 11 the frame gives only the outer edge.
        var margin = IconBarPlacement.Margin(false, false, SkinPadding, 88, 62);

        Assert.Equal(new Thickness(2, 0, 13, 0), margin);
    }

    [Fact]
    public void OpenOnTheRight_MatchesTheFramePaddingOnTheContentSide()
    {
        var margin = IconBarPlacement.Margin(false, true, SkinPadding, 88, 62);

        Assert.Equal(new Thickness(13, 0, 2, 0), margin);
    }

    [Fact]
    public void Collapsed_CentresTheBarInTheStrip()
    {
        // 88 wide less 11 padding each side leaves 66 for a 62-wide bar: 2 spare on each side.
        var margin = IconBarPlacement.Margin(true, false, SkinPadding, 88, 62);

        Assert.Equal(new Thickness(2, 0, 0, 0), margin);
    }

    [Fact]
    public void Collapsed_WithNoRoomToSpare_HugsTheOuterPadding()
    {
        var margin = IconBarPlacement.Margin(true, false, SkinPadding, 80, 62);

        Assert.Equal(new Thickness(0), margin);
    }
}
