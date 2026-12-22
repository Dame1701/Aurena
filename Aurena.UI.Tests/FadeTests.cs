// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Common;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Xunit;

namespace Aurena.UI.Tests;

// Whether the app's two fades actually fade.
//
// Every previous attempt at these was reasoned about rather than run, and each one was wrong in a way
// that only showed up on screen: one snapped because the gate asked the wrong question, one flickered
// because an animation and a transition were driving the same property. A mid-flight opacity is the only
// evidence that settles it — a control that jumps is at its end value on the very next frame, and one
// that fades is somewhere in between.
public class FadeTests
{
    // Comfortably inside the 180 ms transition, and far enough in to be past any first-frame settling.
    private static readonly TimeSpan MidFade = TimeSpan.FromMilliseconds(80);

    [AvaloniaFact]
    public void ADisabledBlock_FadesDownRatherThanSnapping()
    {
        var (window, panel) = Show(new StackPanel { Children = { new Button { Content = "Reset" } } });

        panel.IsEnabled = false;
        Settle(window);
        var duringFade = panel.Opacity;

        Advance(window, TimeSpan.FromMilliseconds(400));

        Assert.True(
            duringFade is > 0.55 and < 1.0,
            $"A disabled block went straight to {duringFade:F3}. The app-wide opacity transition is not "
            + "reaching it, so switching a section off snaps instead of fading.");
        Assert.InRange(panel.Opacity, 0.3, 0.8);
    }

    [AvaloniaFact]
    public void ReEnabling_FadesBackUp()
    {
        var (window, panel) = Show(new StackPanel { Children = { new Button() } });
        panel.IsEnabled = false;
        Advance(window, TimeSpan.FromMilliseconds(400));

        panel.IsEnabled = true;
        Settle(window);
        var duringFade = panel.Opacity;

        Advance(window, TimeSpan.FromMilliseconds(400));

        Assert.True(duringFade is > 0.55 and < 1.0, $"Re-enabling snapped back to {duringFade:F3}.");
        Assert.Equal(1.0, panel.Opacity, 2);
    }

    [AvaloniaFact]
    public void ADisabledControlInsideADisabledBlock_TakesTheDimOnlyOnce()
    {
        // IsEnabled propagates, so every control inside a disabled panel is disabled too — and opacity
        // multiplies down the tree. Without the descendant rule the button would land at 0.75 × 0.75,
        // leaving parts of one block visibly fainter than others.
        var button = new Button { Content = "Reset" };
        var (window, panel) = Show(new StackPanel { Children = { button } });

        panel.IsEnabled = false;
        Advance(window, TimeSpan.FromMilliseconds(400));

        Assert.InRange(panel.Opacity, 0.3, 0.8);
        Assert.Equal(1.0, button.Opacity, 2);
    }

    [AvaloniaFact]
    public void RevealingARowThatStartedHidden_FadesItIn()
    {
        // The case the IsLoaded gate got wrong: a row that starts hidden is never measured, so it never
        // loads — and its first appearance, the one actually being watched, was the one that snapped.
        var row = new Border();
        Reveal.SetIsVisible(row, false);
        var (window, _) = Show(new StackPanel { Children = { row } });

        Assert.False(row.IsVisible);

        Reveal.SetIsVisible(row, true);
        Settle(window);
        var duringFade = row.Opacity;

        Advance(window, TimeSpan.FromMilliseconds(400));

        Assert.True(row.IsVisible, "A revealed row never entered the layout.");
        Assert.True(
            duringFade < 1.0,
            $"A row that started hidden appeared at {duringFade:F3} on its first frame — it snapped in "
            + "rather than fading.");
        Assert.Equal(1.0, row.Opacity, 2);
    }

    [AvaloniaFact]
    public void HidingARow_FadesOutBeforeItLeavesTheLayout()
    {
        var row = new Border();
        Reveal.SetIsVisible(row, true);
        var (window, _) = Show(new StackPanel { Children = { row } });

        Reveal.SetIsVisible(row, false);
        Settle(window);

        Assert.True(
            row.IsVisible,
            "The row left the layout on the same frame it was hidden, so there was no fade to see.");
        Assert.True(row.Opacity < 1.0, $"The row was still fully opaque ({row.Opacity:F3}) after hiding.");

        Advance(window, TimeSpan.FromMilliseconds(400));

        Assert.False(row.IsVisible, "The row faded out but never left the layout, so its space is still held.");
    }

    [AvaloniaFact]
    public void ShownAgainMidFade_TheRowComesBackRatherThanVanishing()
    {
        // A value that flips back while the fade-out is still in flight must cancel the pending removal.
        // Left to land, it would pull a row the binding had just asked for back out of the layout.
        var row = new Border();
        Reveal.SetIsVisible(row, true);
        var (window, _) = Show(new StackPanel { Children = { row } });

        Reveal.SetIsVisible(row, false);
        Advance(window, TimeSpan.FromMilliseconds(60));
        Reveal.SetIsVisible(row, true);
        Advance(window, TimeSpan.FromMilliseconds(400));

        Assert.True(row.IsVisible, "The pending hide still fired after the row was shown again.");
        Assert.Equal(1.0, row.Opacity, 2);
    }

    [AvaloniaFact]
    public void TheRevealFade_RunsAtTheSameSpeedAsTheDisabledFade()
    {
        // A control that appears and one that merely dims should move at the same speed, or the page has
        // two different ideas of how fast it is. The two durations are declared in different places —
        // one in C#, one in the style sheet — so this reads the real one off a styled control and holds
        // them together rather than trusting them to be edited in step.
        var (_, row) = Show(new Border());

        var fade = row.Transitions?.OfType<DoubleTransition>()
            .FirstOrDefault(transition => transition.Property == Visual.OpacityProperty);

        Assert.NotNull(fade);
        Assert.Equal(fade.Duration, Reveal.Duration);
    }

    [AvaloniaFact]
    public void TheRevealFade_IsTheOnlyThingDrivingOpacity()
    {
        // The double-flicker guard. When Reveal both animated the opacity and then assigned it, the
        // assignment set the app-wide transition running behind the animation and the control faded
        // twice. An animation left to finish on its own settles once and stays put.
        var row = new Border();
        Reveal.SetIsVisible(row, true);
        var (window, _) = Show(new StackPanel { Children = { row } });

        Reveal.SetIsVisible(row, false);
        Advance(window, TimeSpan.FromMilliseconds(400));
        Reveal.SetIsVisible(row, true);
        Advance(window, TimeSpan.FromMilliseconds(400));

        // Settled, and still settled a further beat later — a second mechanism would show up here as
        // opacity still moving after the fade should have finished.
        var afterFade = row.Opacity;
        Advance(window, TimeSpan.FromMilliseconds(200));

        Assert.Equal(1.0, afterFade, 2);
        Assert.Equal(afterFade, row.Opacity, 3);
    }

    [AvaloniaFact]
    public void ReEnabling_DoesNotDipTheContentsPartWayThrough()
    {
        // The double fade. Two rules decide the dim — every disabled control takes it, and any disabled
        // control inside another gives it back — so which one applies to a child depends on whether its
        // ancestor still counts as disabled at that instant. Enabling propagates down the tree, so there
        // is a moment when the parent has been re-enabled and the child has not; the child stops being
        // "nested inside a disabled control" while still being disabled itself, takes the dim it had
        // been exempt from, and fades back out of it. On screen the block fades up, drops, and fades up
        // again.
        var button = new Button { Content = "Reset" };
        var (window, panel) = Show(new StackPanel { Children = { button } });

        panel.IsEnabled = false;
        Advance(window, TimeSpan.FromMilliseconds(400));

        panel.IsEnabled = true;

        // Sampled every frame across the whole fade: the dip is a handful of frames and an end-state
        // assertion sails straight past it.
        var lowest = 1.0;
        for (var frame = 0; frame < 40; frame++)
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            lowest = Math.Min(lowest, button.Opacity);
            Thread.Sleep(8);
        }

        Assert.True(
            lowest > 0.95,
            $"While the block was fading back in, its contents dropped to {lowest:F3} — so the block "
            + "fades up, resets, and fades up again.");
    }

    // A window holding the content, shown and settled so everything has been measured and realised once.
    private static (Window Window, T Content) Show<T>(T content) where T : Control
    {
        var window = new Window { Content = content, Width = 400, Height = 300 };
        window.Show();
        Settle(window);
        return (window, content);
    }

    // Let posted work run and present one frame, so a transition has started and its first interpolated
    // value is on the control — but no more than that, which is what makes a mid-flight reading mean
    // something.
    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    // Advance far enough for any transition to have finished.
    //
    // Real time, not a frame count: a transition interpolates against the wall clock and asks the frame
    // clock only when to sample it, so ticking a thousand frames in a millisecond moves a 180 ms fade by
    // a millisecond's worth. (Measured: 320 "frames" of ticking left a fade at 0.997.) Sleeping in a test
    // is normally a smell; here the elapsed time IS the thing under test.
    private static void Advance(Window window, TimeSpan duration)
    {
        var deadline = DateTime.UtcNow + duration;
        while (DateTime.UtcNow < deadline)
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(8);
        }

        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }
}
