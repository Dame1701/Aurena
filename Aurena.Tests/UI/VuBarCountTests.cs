// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Common;

namespace Aurena.Tests.UI;

// The transport meter sizes its bar count from its width rather than carrying a fixed count, so the bars
// keep their thickness as the window grows instead of a fixed number of them stretching ever wider.
public sealed class VuBarCountTests
{
    [Fact]
    public void AWiderControl_GetsMoreBarsOfTheSameThickness()
    {
        var narrow = VuBarsControl.ComputeBarCount(800, 14);
        var wide = VuBarsControl.ComputeBarCount(1920, 14);

        Assert.True(wide > narrow, $"a wider meter should fit more bars (narrow {narrow}, wide {wide})");
        Assert.Equal(57, narrow);
        Assert.Equal(137, wide);
    }

    [Fact]
    public void NoPitch_LeavesTheCountToTheCaller()
    {
        // 0 means "not set" — the control then honours an explicit BarCount, or one bar per source band.
        Assert.Equal(0, VuBarsControl.ComputeBarCount(1200, 0));
    }

    [Fact]
    public void AnUnmeasuredControl_YieldsNoCount()
    {
        Assert.Equal(0, VuBarsControl.ComputeBarCount(0, 14));
    }

    [Fact]
    public void AVeryNarrowMeter_StillDrawsEnoughBarsToRead()
    {
        Assert.Equal(4, VuBarsControl.ComputeBarCount(20, 14));
    }

    [Fact]
    public void AVeryFinePitch_IsCappedRatherThanDrawingThousandsOfSubPixelBars()
    {
        Assert.Equal(512, VuBarsControl.ComputeBarCount(8000, 1));
    }
}
