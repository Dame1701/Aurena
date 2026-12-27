// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;

namespace Aurena.Tests.UI;

// The editor icon bar must sit centred between the panel's visible frame and the editor content. The skin's ornament
// frame pads only the panel's outer edges, and the ornament itself fills some of that padding, so the content side
// is given only the padding the ornament leaves showing.
public sealed class IconBarPlacementTests
{
    private static readonly Thickness SkinPadding = new(11);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OpeningAndClosing_LeavesTheIconsWhereTheyAre(bool onRight)
    {
        var open = IconBarPlacement.Margin(false, onRight, SkinPadding, 88, 62, 0);
        var collapsed = IconBarPlacement.Margin(true, onRight, SkinPadding, 88, 62, 0);

        Assert.Equal(onRight ? collapsed.Right : collapsed.Left, onRight ? open.Right : open.Left);
    }

    [Fact]
    public void OpenOnTheLeft_MatchesTheFramePaddingOnTheContentSide()
    {
        // 2 spare either side of the 62-wide bar in the 88 strip, plus the 11 the frame gives only the outer edge.
        var margin = IconBarPlacement.Margin(false, false, SkinPadding, 88, 62, 0);

        Assert.Equal(new Thickness(2, 0, 13, 0), margin);
    }

    [Fact]
    public void OpenOnTheRight_MatchesTheFramePaddingOnTheContentSide()
    {
        var margin = IconBarPlacement.Margin(false, true, SkinPadding, 88, 62, 0);

        Assert.Equal(new Thickness(13, 0, 2, 0), margin);
    }

    [Fact]
    public void Collapsed_CentresTheBarInTheStrip()
    {
        // 88 wide less 11 padding each side leaves 66 for a 62-wide bar: 2 spare on each side.
        var margin = IconBarPlacement.Margin(true, false, SkinPadding, 88, 62, 0);

        Assert.Equal(new Thickness(2, 0, 0, 0), margin);
    }

    [Fact]
    public void Collapsed_WithNoRoomToSpare_HugsTheOuterPadding()
    {
        var margin = IconBarPlacement.Margin(true, false, SkinPadding, 80, 62, 0);

        Assert.Equal(new Thickness(0), margin);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Open_WithADeepOrnament_GivesTheContentSideTheSameVisibleGapAsTheOuterSide(bool onRight)
    {
        // The ornament fills 9 of the 11 padding, so only 2 of it shows on the outer side: the content side gets
        // the 2 spare plus those 2, not the full 11.
        var margin = IconBarPlacement.Margin(false, onRight, SkinPadding, 88, 62, 9);

        Assert.Equal(onRight ? new Thickness(4, 0, 2, 0) : new Thickness(2, 0, 4, 0), margin);
    }

    [Fact]
    public void Open_WithAnOrnamentDeeperThanThePadding_AddsNothingOnTheContentSide()
    {
        var margin = IconBarPlacement.Margin(false, false, SkinPadding, 88, 62, 20);

        Assert.Equal(new Thickness(2, 0, 2, 0), margin);
    }

    [Theory]
    [InlineData(400, 160, 40)]   // the icon bar on the right pushes the content's centre left of the frame's
    [InlineData(400, 240, -40)]  // on the left it pushes it right
    [InlineData(400, 200, 0)]
    public void The_editor_title_is_shifted_onto_the_frames_centre_line(double frameWidth, double headerCentre, double expected)
    {
        Assert.Equal(expected, IconBarPlacement.TitleOffset(frameWidth, headerCentre));
    }
}
