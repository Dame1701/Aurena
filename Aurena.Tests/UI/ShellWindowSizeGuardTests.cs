// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Controls;

namespace Aurena.Tests.UI;

// The guard resizes the shell window out from under the user, so what is pinned here is mostly the silence:
// every state in which it must decide there is nothing wrong. A version that got one of these wrong resized
// the window 14,340 times in a day, which is how the compact and fullscreen modes came apart.
public class ShellWindowSizeGuardTests
{
    private static readonly Size Client = new(1800, 1007);

    private static string? Diagnose(
        Size? arranged = null,
        Size? platform = null,
        Size baselineOffset = default,
        double renderScaling = 2,
        double lastScaling = 2,
        WindowState state = WindowState.Normal,
        double minHeight = 0,
        double maxHeight = double.PositiveInfinity) =>
        ShellWindowSizeGuard.Diagnose(
            arranged ?? Client,
            platform ?? Client,
            baselineOffset,
            renderScaling,
            lastScaling,
            state,
            minHeight,
            maxHeight);

    [Fact]
    public void Leaves_a_retina_window_whose_sizes_agree_alone()
    {
        // RenderScaling is the backing scale — 2 on Retina — and a macOS Screen reports the desktop scale,
        // which is always 1. Reading one against the other made this window look permanently faulty.
        Assert.Null(Diagnose());
    }

    [Fact]
    public void Detects_an_arranged_size_the_platform_has_moved_past()
    {
        // The wake fault: macOS reports the real window while Avalonia still lays out into the quarter it was
        // last told about.
        Assert.NotNull(Diagnose(arranged: new Size(900, 503)));
    }

    [Fact]
    public void Detects_a_stale_arranged_size_on_either_axis()
    {
        Assert.NotNull(Diagnose(arranged: new Size(900, 1007)));
        Assert.NotNull(Diagnose(arranged: new Size(1800, 503)));
    }

    [Fact]
    public void Detects_a_scaling_that_has_changed_since_the_last_tick()
    {
        Assert.NotNull(Diagnose(renderScaling: 1, lastScaling: 2));
    }

    [Fact]
    public void Leaves_the_gap_the_window_has_always_had_alone()
    {
        // Where Avalonia draws the decorations itself it arranges into the platform's client area less an
        // inset, so the two never match exactly — that constant is the baseline, not a fault.
        Assert.Null(Diagnose(platform: new Size(1800, 1035), baselineOffset: new Size(0, 28)));
    }

    [Fact]
    public void Leaves_a_sub_pixel_difference_alone()
    {
        Assert.Null(Diagnose(arranged: new Size(1799.5, 1007)));
    }

    [Fact]
    public void Says_nothing_about_a_window_that_is_not_mapped()
    {
        Assert.Null(Diagnose(platform: new Size(0, 0)));
        Assert.Null(Diagnose(platform: new Size(1800, 0)));
    }

    [Theory]
    [InlineData(WindowState.FullScreen)]
    [InlineData(WindowState.Maximized)]
    [InlineData(WindowState.Minimized)]
    public void Leaves_a_window_the_platform_is_sizing_alone(WindowState state)
    {
        // Entering fullscreen moves the sizes apart for as long as the transition takes, and a resize sent
        // into that is a resize the shell has to fight.
        Assert.Null(Diagnose(arranged: new Size(900, 503), state: state));
        Assert.Null(Diagnose(renderScaling: 1, lastScaling: 2, state: state));
    }

    [Fact]
    public void Leaves_a_window_the_app_has_locked_to_a_height_alone()
    {
        // Compact mode locks min and max height together and sets an explicit width; a guard resizing on top
        // of that is what collapsed the shell on every mode change.
        Assert.Null(Diagnose(arranged: new Size(900, 503), minHeight: 96, maxHeight: 96));
    }

    [Fact]
    public void Still_watches_a_window_that_is_merely_bounded()
    {
        // The expanded compact mode raises the ceiling rather than locking it — a real range, not a lock.
        Assert.NotNull(Diagnose(arranged: new Size(900, 503), minHeight: 0, maxHeight: 10000));
    }

    [Fact]
    public void Has_the_platform_calls_it_needs_on_this_avalonia()
    {
        // Both the live size read and the resize are reflective, because Avalonia's reference assembly hides
        // them. An upgrade that moves either one leaves the guard inert, so it is caught here instead.
        Assert.True(ShellWindowSizeGuard.IsSupported);
    }
}
