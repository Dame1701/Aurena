// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Avalonia;

namespace Aurena.Tests.UI;

// The guard's whole judgement is this one predicate: it decides whether a client area that no longer fills its
// frame is the macOS wake fault (recover) or an ordinary decoration change (leave alone). Getting the second
// case wrong would have it fighting the user mid-resize, so both sides are pinned here.
public class ShellWindowSizeGuardTests
{
    // A 1280x800 window with a macOS title bar: the frame is 28pt taller than the client area.
    private static readonly Size Frame = new(1280, 828);
    private static readonly Size Decoration = new(0, 28);

    [Fact]
    public void Detects_the_client_area_halving_inside_an_unchanged_frame()
    {
        // The reported wake fault: the title bar keeps its size, the content lays out to a quarter of the area.
        var collapsed = new Size(640, 400);

        Assert.True(ShellWindowSizeGuard.IsClientCollapsed(Frame, collapsed, Decoration));
    }

    [Fact]
    public void Leaves_a_healthy_client_area_alone()
    {
        Assert.False(ShellWindowSizeGuard.IsClientCollapsed(Frame, new Size(1280, 800), Decoration));
    }

    [Fact]
    public void Leaves_a_window_the_user_resized_alone()
    {
        // A real resize shrinks the frame with the client area, so the two still agree — however small it gets.
        Assert.False(ShellWindowSizeGuard.IsClientCollapsed(new Size(400, 328), new Size(400, 300), Decoration));
    }

    [Fact]
    public void Leaves_a_decoration_change_alone()
    {
        // Baselined while borderless (no decoration), then the title bar comes back: the client area loses those
        // 28 points against the same frame, which must not read as a collapse.
        Assert.False(ShellWindowSizeGuard.IsClientCollapsed(Frame, new Size(1280, 800), default));
    }

    [Fact]
    public void Detects_a_collapse_on_either_axis()
    {
        Assert.True(ShellWindowSizeGuard.IsClientCollapsed(Frame, new Size(1280, 400), Decoration));
        Assert.True(ShellWindowSizeGuard.IsClientCollapsed(Frame, new Size(640, 800), Decoration));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1280, 28)]
    public void Says_nothing_about_a_frame_with_no_room_in_it(double frameWidth, double frameHeight)
    {
        // A window that isn't mapped yet has no usable frame, so there is no relationship to judge.
        Assert.False(ShellWindowSizeGuard.IsClientCollapsed(new Size(frameWidth, frameHeight), default, Decoration));
    }
}
