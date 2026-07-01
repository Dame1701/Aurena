// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace Aurena.UI.Common;

// Chrome (borderless window, drop shadow, title bar, resize grip) lives in the
// shared style at Themes/Controls/WindowDialog.axaml; this type only wires up the
// drag/resize behaviour that the template's named parts expose.
public class WindowDialog : Window
{
    // Opt-in proportional height for workspace dialogs (e.g. a merge/edit panel with a scrolling list):
    // set HeightFraction="0.85" instead of a hard-coded Height, and the dialog opens at that fraction of
    // the screen's height, content scrolling inside. Unset (NaN) = normal size-to-content behaviour.
    public static readonly StyledProperty<double> HeightFractionProperty =
        AvaloniaProperty.Register<WindowDialog, double>(nameof(HeightFraction), double.NaN);

    public double HeightFraction
    {
        get => GetValue(HeightFractionProperty);
        set => SetValue(HeightFractionProperty, value);
    }

    public WindowDialog()
    {
        // SizeToContent and WindowStartupLocation MUST be local values, not style setters. On X11
        // (used directly and under Wayland via Xwayland) styling is applied AFTER the window's initial
        // layout pass, so a style-set SizeToContent arrives too late to size the window (it comes up at
        // ~screen height) and style-set CenterOwner misses the initial positioning (it opens off-centre).
        // Setting them here as local values restores the behaviour that regressed when the dialog chrome
        // moved from AXAML-on-the-window to a theme Style (the old AXAML set these on the window instance).
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        this.GetObservable(WindowStateProperty).Subscribe(state =>
        {
            if (state == WindowState.Minimized)
            {
                WindowState = WindowState.Normal;
            }
        });
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);

        var titleBar = e.NameScope.Find<TextBlock>("PART_TitleBar");
        if (titleBar is not null)
        {
            titleBar.PointerPressed += (_, pe) => BeginMoveDrag(pe);
        }

        var grip = e.NameScope.Find<Border>("PART_ResizeGrip");
        if (grip is not null)
        {
            grip.PointerPressed += (_, pe) => BeginResizeDrag(WindowEdge.SouthEast, pe);
        }

        ApplyHeightFraction();
    }

    // Runs pre-map (from OnApplyTemplate), so the height sticks on X11 — unlike a post-open resize.
    // Sized to the screen (not the owner window): predictable, doesn't track the app window's size, and
    // identical on the fullscreen kiosk. The owner's bounds aren't populated this early anyway.
    private void ApplyHeightFraction()
    {
        var fraction = HeightFraction;
        if (double.IsNaN(fraction) || fraction <= 0)
        {
            return;
        }

        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen is null)
        {
            return;
        }

        // WorkingArea is physical pixels; convert to DIPs with the screen's own scaling.
        var screenHeight = screen.WorkingArea.Height / screen.Scaling;
        SizeToContent = SizeToContent.Manual;
        Height = screenHeight * Math.Min(fraction, 1.0);
    }
}
