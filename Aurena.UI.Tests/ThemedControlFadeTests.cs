// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Xunit;

namespace Aurena.UI.Tests;

// The controls Semi themes, as opposed to the bare panels the other tests reach for.
//
// This exists because the first real-view test proved nothing about them: the element it found was a
// StackPanel, which no theme styles, so it was always going to get the app-wide transition. The controls
// the equaliser actually disables — a ComboBox, a Button, a DropDownButton, an ItemsControl — all carry a
// Semi control theme, and a theme that declares its own Transitions replaces the collection rather than
// adding to it.
public class ThemedControlFadeTests
{
    [AvaloniaTheory]
    [MemberData(nameof(ThemedControls))]
    public void EveryThemedControl_CarriesTheOpacityTransition(string name, Func<Control> create)
    {
        _ = name;
        var control = create();
        Show(control);

        var fade = control.Transitions?.OfType<DoubleTransition>()
            .FirstOrDefault(transition => transition.Property == Visual.OpacityProperty);

        Assert.True(
            fade is not null,
            $"A {control.GetType().Name} has no opacity transition, so it cannot fade when it is "
            + "disabled. Its control theme declares Transitions of its own, and Transitions is one "
            + "property holding a whole collection — so the theme's collection replaces the app-wide "
            + $"one entirely. Transitions present: {Describe(control)}");
    }

    [AvaloniaTheory]
    [MemberData(nameof(ThemedControls))]
    public void EveryThemedControl_FadesWhenDisabled(string name, Func<Control> create)
    {
        _ = name;
        var control = create();
        var window = Show(control);

        control.IsEnabled = false;
        Settle(window);

        Assert.True(
            control.Opacity is > 0.55 and < 1.0,
            $"A {control.GetType().Name} went straight to {control.Opacity:F3} when disabled rather than "
            + "fading there.");
    }

    public static TheoryData<string, Func<Control>> ThemedControls() => new()
    {
        { "Button", () => new Button { Content = "Reset" } },
        { "ComboBox", () => new ComboBox() },
        { "DropDownButton", () => new DropDownButton { Content = "Presets" } },
        { "ItemsControl", () => new ItemsControl() },
        { "ToggleSwitch", () => new ToggleSwitch() },
        { "Slider", () => new Slider() },
        { "TextBlock", () => new TextBlock { Text = "label" } },
        { "StackPanel", () => new StackPanel() }
    };

    private static string Describe(Control control)
        => control.Transitions is null
            ? "none at all"
            : string.Join(", ", control.Transitions.Select(t => t.GetType().Name));

    private static Window Show(Control content)
    {
        var window = new Window { Content = content, Width = 400, Height = 300 };
        window.Show();
        Settle(window);
        return window;
    }

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }
}
