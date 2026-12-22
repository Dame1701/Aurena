// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;

namespace Aurena.UI.Common;

// Chrome (borderless window, drop shadow, title bar, resize grip) lives in the
// shared style at Themes/Controls/WindowDialog.axaml; this type only wires up the
// drag/resize behaviour that the template's named parts expose.
public class WindowDialog : Window
{
    // Uniform inset from the window edge to the content, for every dialog. Applied to the content element
    // itself (see OnApplyTemplate) rather than the template's ContentPresenter: whichever Window template is
    // active hosts the content, and a child's Margin is always honoured — a Padding on our own template's
    // presenter is swallowed when Semi's Window template (loaded after ours) wins.
    private const double ContentInset = 18;

    // Opt-in proportional height for workspace dialogs (e.g. a merge/edit panel with a scrolling list):
    // set HeightFraction="0.85" instead of a hard-coded Height, and the dialog opens at that fraction of
    // the screen's height, content scrolling inside. Unset (NaN) = normal size-to-content behaviour.
    public static readonly StyledProperty<double> HeightFractionProperty =
        AvaloniaProperty.Register<WindowDialog, double>(nameof(HeightFraction), double.NaN);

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

        // Second attempt at the proportional height. The pre-map pass in OnApplyTemplate is the one whose
        // height sticks on X11, but an unmapped window often has no screen to measure against yet, and
        // ApplyHeightFraction silently returns when it finds none — leaving SizeToContent=Height and a
        // dialog sized to its content. By Opened the window is mapped and Screens resolves, so this catches
        // the case the pre-map pass missed.
        //
        // Re-centring is not optional here: CenterOwner positions the window on show, using whatever height
        // it had then, so changing the height afterwards leaves it sitting at an offset computed for the old
        // size. When the pre-map pass already applied, this recomputes the same position and does nothing.
        Opened += (_, _) =>
        {
            ApplyOwnerSizeCap();
            if (ApplyHeightFraction())
            {
                // Posted, not called inline: a Position set during Opened is discarded on X11, where the
                // window manager applies its own placement around map time and overwrites whatever we set.
                // Running after the current batch lets that placement land first, so ours is the last word.
                Dispatcher.UIThread.Post(CentreVerticallyOnOwner, DispatcherPriority.Background);
            }
        };

        this.GetObservable(WindowStateProperty).Subscribe(state =>
        {
            if (state == WindowState.Minimized)
            {
                WindowState = WindowState.Normal;
            }
        });
    }

    // The application's main window, or null when there is none (headless, or before start-up has finished).
    public static Window? MainWindow
        => (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;

    public double HeightFraction
    {
        get => GetValue(HeightFractionProperty);
        set => SetValue(HeightFractionProperty, value);
    }

    // Shows this dialog modally over the main window and completes when it closes. With no main window to own
    // it, shows it free-standing instead, so a prompt is never silently dropped.
    public async Task ShowModalAsync()
    {
        if (MainWindow is { } owner)
        {
            await ShowDialog(owner);
            return;
        }

        var closed = new TaskCompletionSource();
        Closed += (_, _) => closed.TrySetResult();
        Show();
        await closed.Task;
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);

        // Inset the content from the window edge. A dialog that sets its own root Margin (e.g. edge-to-edge
        // content) opts out — IsSet is only true when a margin was assigned explicitly.
        if (Content is Control content && !content.IsSet(MarginProperty))
        {
            content.Margin = new Thickness(ContentInset);
        }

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
    // Returns whether a fraction was actually applied, so the caller knows the height moved.
    private bool ApplyHeightFraction()
    {
        var fraction = HeightFraction;
        if (double.IsNaN(fraction) || fraction <= 0)
        {
            return false;
        }

        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen is null)
        {
            return false;
        }

        // WorkingArea is physical pixels; convert to DIPs with the screen's own scaling.
        var screenHeight = screen.WorkingArea.Height / screen.Scaling;
        var target = screenHeight * Math.Min(fraction, 1.0);

        // Never taller than the owner (main) window — the cap ApplyOwnerSizeCap set.
        if (!double.IsNaN(MaxHeight) && MaxHeight > 0)
        {
            target = Math.Min(target, MaxHeight);
        }

        SizeToContent = SizeToContent.Manual;
        Height = target;
        return true;
    }

    // Cap the dialog so it never opens larger than the owner (main) window. The owner's bounds are only
    // populated once it is shown, so this runs from Opened rather than the pre-map pass. Small dialogs are
    // unaffected; only a large one (e.g. Merge Albums) is clamped down to the app window.
    private void ApplyOwnerSizeCap()
    {
        if (Owner is not Window owner)
        {
            return;
        }

        var size = owner.Bounds.Size;
        if (size.Width > 0)
        {
            MaxWidth = size.Width;
        }

        if (size.Height > 0)
        {
            MaxHeight = size.Height;
        }
    }

    // Only the vertical axis: the width never changes after CenterOwner ran, so the horizontal position it
    // chose is still correct and recomputing it would only risk drift.
    //
    // Centred on the OWNER (the app window), so the dialog reads as belonging to the app and always lands on the
    // same monitor. This looks right only because the height is capped to the owner first (ApplyOwnerSizeCap +
    // the Math.Min in ApplyHeightFraction): a dialog that can never be taller than the app window always fits
    // centred within it, so there is no overflow to push it off. Without that cap a screen-tall dialog centred
    // on a smaller/low app window drifts down — which is the cap's whole reason for running before this.
    private void CentreVerticallyOnOwner()
    {
        if (WindowStartupLocation != WindowStartupLocation.CenterOwner || Owner is not Window owner)
        {
            return;
        }

        // Position is in physical pixels while Bounds/Height are DIPs, so both sides are scaled up before
        // they are compared — mixing the two silently mis-centres on any display that is not at 100%.
        var ownerHeight = (int)(owner.Bounds.Height * owner.RenderScaling);
        var ourHeight = (int)(Height * RenderScaling);

        Position = new PixelPoint(Position.X, owner.Position.Y + (ownerHeight - ourHeight) / 2);
    }
}