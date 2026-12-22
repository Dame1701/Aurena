// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Common;
using Aurena.UI.Editors;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Xunit;

namespace Aurena.UI.Tests;

// The real view, driven by the real view model, rather than a Border standing in for one.
//
// FadeTests proves the two mechanisms work on a control in a window. It passed while the app did not,
// which is the whole reason this file exists: what a rule does to a hand-built control and what it does
// to the actual XAML — nested in the panels, rows and content controls the editors are really made of —
// are different questions, and only the second one is the app.
public class AudioProcessingViewFadeTests
{
    [AvaloniaFact]
    public void TurningOnBitPerfect_FadesTheCrossfadeControlsDown()
    {
        var (window, view, model) = Show(new CrossfadeSettingsView());

        // The panel the view disables — found the way the view declares it, by walking to the element
        // whose IsEnabled the binding drives.
        var controls = Disabled(view);
        Assert.NotNull(controls);
        Assert.Equal(1.0, controls.Opacity, 2);

        model.BitPerfect = true;
        Settle(window);

        Assert.False(controls.IsEnabled, "Turning on bit-perfect did not disable the crossfade controls.");
        Assert.True(
            controls.Opacity is > 0.55 and < 1.0,
            $"The crossfade controls went straight to {controls.Opacity:F3} when bit-perfect came on. In "
            + "the real view the app-wide opacity transition is not reaching them, so the section snaps.");

        Advance(window, TimeSpan.FromMilliseconds(400));

        // A range, not the exact figure: the dim is a design value that gets tuned by looking at it (it
        // has already gone from 0.75, which was invisible in the app, to 0.55). What must not change is
        // that it lands somewhere clearly dimmed and still readable.
        Assert.InRange(controls.Opacity, 0.3, 0.8);
    }

    [AvaloniaFact]
    public void TheWarningRow_FadesInRatherThanAppearing()
    {
        var (window, view, model) = Show(new CrossfadeSettingsView());

        var warning = view.GetVisualDescendants().OfType<SettingRow>()
            .FirstOrDefault(row => Reveal.GetIsVisible(row) is not null);
        Assert.NotNull(warning);
        Assert.False(warning.IsVisible);

        model.BitPerfect = true;
        Settle(window);

        Assert.True(warning.IsVisible, "The warning row never entered the layout.");
        Assert.True(
            warning.Opacity < 1.0,
            $"The warning row arrived at {warning.Opacity:F3} on its first frame — it appeared rather "
            + "than faded, which is exactly what it looks like on screen.");

        Advance(window, TimeSpan.FromMilliseconds(400));
        Assert.Equal(1.0, warning.Opacity, 2);
    }

    [AvaloniaFact]
    public void TheWarningRow_OpensItsSpaceRatherThanTakingItInOneFrame()
    {
        // The half the fade does not cover. This row appears at the TOP of its section, so the instant
        // its space exists everything below it is shoved down a row — which reads as a snap however
        // smoothly the row itself arrives. The fade and the height are two different questions and the
        // row needs both answered.
        var (window, view, model) = Show(new CrossfadeSettingsView());

        // By its content rather than its descendants: while the row is hidden and its space closed, the
        // SettingRow's template has never been applied, so the WarningLine inside it does not yet exist
        // as a visual to search for.
        var space = view.GetVisualDescendants().OfType<AnimatedHeightContentControl>()
            .FirstOrDefault(host => host.Content is SettingRow);

        Assert.NotNull(space);
        var closed = space.Bounds.Height;

        model.BitPerfect = true;
        Settle(window);
        var opening = space.Bounds.Height;

        Advance(window, TimeSpan.FromMilliseconds(600));

        Assert.True(
            space.Bounds.Height > closed,
            "The warning row's space never opened, so the row has nowhere to appear.");
        // Well short of the settled height on the first frame, for the same reason as the close above.
        Assert.True(
            opening < space.Bounds.Height * 0.5,
            $"The row's space jumped to {opening:F0} px of its eventual {space.Bounds.Height:F0} px on "
            + "the first frame — everything below it moves in one step.");
    }

    [AvaloniaFact]
    public void TheWarningRow_ClosesItsSpaceRatherThanDroppingIt()
    {
        // The other direction, which is not symmetrical for free: opening starts from a height of zero
        // and grows to whatever the content measures, while closing has to start from a height that is
        // about to stop existing — the row is on its way out at the same time.
        var (window, view, model) = Show(new CrossfadeSettingsView());

        model.BitPerfect = true;
        Advance(window, TimeSpan.FromMilliseconds(700));

        var space = view.GetVisualDescendants().OfType<AnimatedHeightContentControl>()
            .FirstOrDefault(host => host.Content is SettingRow);
        Assert.NotNull(space);

        var open = space.Bounds.Height;
        Assert.True(open > 0, "The warning row's space never opened, so there is nothing to close.");

        model.BitPerfect = false;
        Settle(window);
        var closing = space.Bounds.Height;

        Advance(window, TimeSpan.FromMilliseconds(700));

        Assert.True(
            space.Bounds.Height < open,
            "The warning row's space never closed — it is still holding the section open.");
        // Near the open height, not merely above the closed one: a height that drops from 60 px to 3 px
        // on the first frame and then eases the last 3 px away is a snap, and "it moved" would call that
        // a pass.
        Assert.True(
            closing > open * 0.5,
            $"The row's space fell from {open:F0} px to {closing:F0} px on the first frame and only "
            + "eased away what was left — which is a snap with a tail, not a close.");
    }

    [AvaloniaFact]
    public void ClosingTheSpace_NeverReportsZeroBeforeTheAnimationStarts()
    {
        // The frame the close used to lose. AnimatedHeightContentControl pinned its height before
        // opening but not before closing, so between IsOpen going false and the animation's first frame
        // any measure that landed in the gap took the "closed" branch and reported zero — the content
        // dropped in one frame and the animation then eased a height that was already gone. It showed
        // only when a measure happened to fall in that window, which is why it read as an intermittent
        // snap on the way out and never on the way in.
        //
        // Measured without letting the dispatcher run the animation first: this is the state the layout
        // would see if it measured immediately.
        var (window, view, model) = Show(new CrossfadeSettingsView());
        model.BitPerfect = true;
        Advance(window, TimeSpan.FromMilliseconds(700));

        var space = view.GetVisualDescendants().OfType<AnimatedHeightContentControl>()
            .FirstOrDefault(host => host.Content is SettingRow);
        Assert.NotNull(space);
        var open = space.Bounds.Height;

        model.BitPerfect = false;
        space.Measure(new Size(600, double.PositiveInfinity));

        Assert.True(
            space.DesiredSize.Height > open * 0.5,
            $"Measured straight after closing, the space wants {space.DesiredSize.Height:F0} px of its "
            + $"{open:F0} px — it has already collapsed, and the close animation has nothing left to do.");
    }

    // The element the view binds IsEnabled on: the panel wrapping the controls the mode withdraws.
    private static Control? Disabled(Control view)
        => view.GetVisualDescendants().OfType<StackPanel>()
            .FirstOrDefault(panel => panel.IsSet(InputElement.IsEnabledProperty));

    private static (Window Window, T View, AudioProcessingEditorViewModel Model) Show<T>(T view)
        where T : Control
    {
        // The designer constructor: the editor without the container, which is all a style needs.
        var model = new AudioProcessingEditorViewModel();
        view.DataContext = model;

        var window = new Window { Content = view, Width = 600, Height = 500 };
        window.Show();
        Settle(window);
        return (window, view, model);
    }

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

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
