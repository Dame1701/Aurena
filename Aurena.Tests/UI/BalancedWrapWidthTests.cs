// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Common;

namespace Aurena.Tests.UI;

// Wrapping text at a fixed cap is what makes a tooltip ugly: a line that spills over by one word reads as
// broken, where the same line spilling by twelve reads as a paragraph. The cap decides how many lines the
// text needs; this decides how wide those lines should be, which is the narrowest width that still fits
// them — so the last line is never a lonely word and no call site has to know what the cap is.
//
// Measured through a stand-in for the real text layout: a width in, a height out. That is the whole of
// what the rule needs, and it is what keeps it testable without a rendered control.
public sealed class BalancedWrapWidthTests
{
    // Text as one long run that wraps at whatever width it is given, ten units per line.
    private static Func<double, double> Text(double width, double lineHeight = 10d)
        => available => Math.Ceiling(width / Math.Max(available, 1d)) * lineHeight;

    [Fact]
    public void TextThatFitsOnOneLine_IsNotStretchedToTheCap()
    {
        // A three-word tooltip in a 320-wide popup is mostly empty popup. The cap is a limit, never a
        // width to fill.
        var width = BalancedWrapWidth.Narrowest(Text(30), cap: 100);

        Assert.InRange(width, 29, 32);
    }

    [Fact]
    public void TextThatNeedsTwoLines_SplitsThemEvenly()
    {
        // The case that started this: 100 units of text in a 60-wide cap is a full line and a stub. Two
        // lines are needed either way, so they may as well be 50 and 50.
        var width = BalancedWrapWidth.Narrowest(Text(100), cap: 60);

        Assert.InRange(width, 49, 52);
    }

    [Fact]
    public void NarrowingIsNeverAllowedToCostALine()
    {
        // The invariant the whole search rests on. Balance is only ever free: whatever the cap decided the
        // text needs, it still gets.
        var text = Text(100);
        var cap = 60d;

        var width = BalancedWrapWidth.Narrowest(text, cap);

        Assert.Equal(text(cap), text(width));
    }

    [Fact]
    public void AWidthThatCannotBeGiven_IsHandedBackUntouched()
    {
        // A tooltip measured before anything constrains it. Nothing to balance against, so nothing is
        // decided here.
        Assert.Equal(double.PositiveInfinity, BalancedWrapWidth.Narrowest(Text(30), double.PositiveInfinity));
        Assert.Equal(0, BalancedWrapWidth.Narrowest(Text(30), cap: 0));
    }

    [Fact]
    public void ContentThatIgnoresItsWidth_IsDrivenAsNarrowAsItLikes()
    {
        // A fixed-size element in a tooltip never gets taller however it is squeezed, so by this rule
        // every width is as good as the last. Harmless: the caller measures at the width this returns and
        // uses the size that comes back, and an element that will not shrink reports the size it wants.
        var width = BalancedWrapWidth.Narrowest(_ => 10d, cap: 320);

        Assert.InRange(width, 0, 2);
    }
}
