// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Xunit;

namespace Aurena.UI.Tests;

// A switched-on toggle should read in the app's accent like every other accented thing on the row.
public class ToggleSwitchAccentTests
{
    [AvaloniaFact]
    public void ACheckedToggle_PaintsItsTrackInTheAccent()
    {
        var (window, toggle) = Show();

        toggle.IsChecked = true;
        Settle(window, TimeSpan.FromMilliseconds(400));

        Assert.Equal(Accent()?.Color, Track(toggle)?.Color);
    }

    [AvaloniaFact]
    public void AnUncheckedToggle_IsLeftToTheTheme()
    {
        // Only the switched-ON track is ours. The off state is Semi's neutral and has no business
        // carrying the accent — that would make every toggle look on.
        var (window, toggle) = Show();

        toggle.IsChecked = false;
        Settle(window, TimeSpan.FromMilliseconds(400));

        Assert.NotEqual(Accent()?.Color, Track(toggle)?.Color);
    }

    [AvaloniaFact]
    public void TheAccentIsNotTakenFromSemisSuccessBrushes()
    {
        // The trap this avoids, and the reason the accent is set on the template rather than by
        // retinting Semi's ToggleSwitchContainerChecked* keys: those keys are not brushes of their own.
        // Semi resolves them to the very same instances as SemiColorSuccess and its scale, and the
        // accent is applied by mutating live brushes in place — so recolouring them to the accent would
        // silently recolour every success indicator in the app with them.
        var app = Application.Current!;

        foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            app.TryGetResource("ToggleSwitchContainerCheckedDefaultBackground", variant, out var toggle);
            app.TryGetResource("SemiColorSuccess", variant, out var success);

            Assert.True(
                ReferenceEquals(toggle, success),
                $"Semi no longer shares one brush between the checked toggle and success in {variant}. "
                + "That is the only reason those resources could not simply be retinted — if it has "
                + "changed, retinting them is now the simpler way to accent the toggle.");
        }
    }

    private static SolidColorBrush? Accent()
        => Application.Current!.TryGetResource("SemiColorPrimary", ThemeVariant.Default, out var brush)
            ? brush as SolidColorBrush
            : null;

    // The track Semi's own theme fills, kept under Semi's part name by Aurena's template so the
    // theme's visuals still bind (see Themes/Controls/ToggleSwitch.axaml).
    private static ISolidColorBrush? Track(ToggleSwitch toggle)
        => toggle.GetVisualDescendants().OfType<Border>()
            .FirstOrDefault(border => border.Name == "SwitchBackgroundBorder")?.Background as ISolidColorBrush;

    private static (Window Window, ToggleSwitch Toggle) Show()
    {
        var toggle = new ToggleSwitch { OnContent = "On", OffContent = "Off" };
        var window = new Window { Content = toggle, Width = 300, Height = 200 };
        window.Show();
        Settle(window, TimeSpan.Zero);
        return (window, toggle);
    }

    // The track carries a 0.2s BrushTransition of Semi's own, so a reading taken on the next frame
    // catches a colour part way between the two and matches neither.
    private static void Settle(Window window, TimeSpan settle)
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();

        var deadline = DateTime.UtcNow + settle;
        while (DateTime.UtcNow < deadline)
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(8);
        }
    }
}
