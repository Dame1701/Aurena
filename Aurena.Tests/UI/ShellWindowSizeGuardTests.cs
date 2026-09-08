// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Avalonia;

namespace Aurena.Tests.UI;

// The guard makes two judgements, and both are about a notification that never arrived: the size Avalonia
// arranges to no longer matching the size the platform reports, and the window's scaling no longer matching the
// screen it is on. The first has to compare Avalonia's cached size against a live platform read — comparing two
// values that are written by the same callback (as ClientSize and FrameSize are) can only ever say they agree.
public class ShellWindowSizeGuardTests
{
    [Fact]
    public void Reads_the_live_platform_client_size_on_this_avalonia()
    {
        // Avalonia's reference assembly hides the platform interface's members, so that read is reflective.
        // It is also the only live value the guard has: without it there is nothing to catch a resize
        // notification that never arrived, and an Avalonia upgrade that renames the member would take the
        // whole size check out silently.
        Assert.True(ShellWindowSizeGuard.CanReadPlatformClientSize);
    }

    [Fact]
    public void Detects_an_arranged_size_the_platform_has_moved_past()
    {
        // The wake fault: macOS reports a 1280x800 window while Avalonia is still laying out into the quarter
        // it last got told about.
        Assert.True(ShellWindowSizeGuard.IsArrangedSizeStale(new Size(640, 400), new Size(1280, 800), default));
    }

    [Fact]
    public void Detects_a_stale_arranged_size_on_either_axis()
    {
        Assert.True(ShellWindowSizeGuard.IsArrangedSizeStale(new Size(640, 800), new Size(1280, 800), default));
        Assert.True(ShellWindowSizeGuard.IsArrangedSizeStale(new Size(1280, 400), new Size(1280, 800), default));
    }

    [Fact]
    public void Leaves_an_arranged_size_the_platform_agrees_with_alone()
    {
        Assert.False(ShellWindowSizeGuard.IsArrangedSizeStale(new Size(1280, 800), new Size(1280, 800), default));
    }

    [Fact]
    public void Leaves_the_gap_the_window_has_always_had_alone()
    {
        // Where Avalonia draws the decorations itself it arranges into the platform's client area less an
        // inset, so the two never match exactly — that constant is the baseline, not a fault.
        var inset = new Size(0, 28);

        Assert.False(ShellWindowSizeGuard.IsArrangedSizeStale(new Size(1280, 800), new Size(1280, 828), inset));
        Assert.True(ShellWindowSizeGuard.IsArrangedSizeStale(new Size(640, 400), new Size(1280, 828), inset));
    }

    [Fact]
    public void Leaves_a_sub_pixel_difference_alone()
    {
        // Sizes cross the boundary as doubles and come back rounded; a fraction of a point is not a fault.
        Assert.False(ShellWindowSizeGuard.IsArrangedSizeStale(new Size(1279.5, 800), new Size(1280, 800), default));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1280, 0)]
    public void Says_nothing_about_a_window_that_is_not_mapped(double platformWidth, double platformHeight)
    {
        Assert.False(ShellWindowSizeGuard.IsArrangedSizeStale(
            new Size(1280, 800),
            new Size(platformWidth, platformHeight),
            default));
    }

    [Fact]
    public void Detects_a_window_scaled_for_a_screen_it_is_no_longer_on()
    {
        Assert.True(ShellWindowSizeGuard.IsScalingStale(1, 2));
        Assert.True(ShellWindowSizeGuard.IsScalingStale(2, 1));
    }

    [Fact]
    public void Leaves_a_window_that_matches_its_screen_alone()
    {
        Assert.False(ShellWindowSizeGuard.IsScalingStale(2, 2));
    }

    [Fact]
    public void Says_nothing_about_a_screen_that_reports_no_scaling()
    {
        Assert.False(ShellWindowSizeGuard.IsScalingStale(2, 0));
    }
}
