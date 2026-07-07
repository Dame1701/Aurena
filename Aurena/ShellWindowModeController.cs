// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace Aurena;

// Owns the shell window's size, resize constraints and the transitions between ShellWindowModes. The window is
// mapped and resizable, so all sizing is explicit-height: SizeToContent silently no-ops on an already-mapped
// window under X11/KWin, but an explicit Height is honoured. The controller knows nothing about Topmost, the
// content shown or geometry persistence — those stay with the view and App.
internal sealed class ShellWindowModeController
{
    // Avalonia's X11 backend only emits the WM max-size hint (PMaxSize) when BOTH max dimensions are finite. We
    // cap maxes to a large finite value instead of PositiveInfinity — 10000 is far beyond any monitor, so resize
    // stays effectively unbounded; macOS/Windows apply each axis independently, so it's a no-op there. It lets
    // the collapsed height lock (min == max) emit its hint so KWin refuses a vertical drag, and lets the expanded
    // state raise the ceiling again so the window can grow.
    private const double ResizeCap = 10000;

    // The compact window's width, and the insight panel's default open height (remembered and updated as the
    // user resizes it).
    private const double CompactWidth = 850.0;
    private const double DefaultPanelHeight = 260.0;

    private readonly Window _window;
    private readonly Border _insightPanel;

    private double _openHeight = DefaultPanelHeight;
    private double _fullWidth;
    private double _fullHeight;

    public ShellWindowModeController(Window window, Border insightPanel)
    {
        _window = window;
        _insightPanel = insightPanel;
    }

    public ShellWindowMode Mode { get; private set; } = ShellWindowMode.Full;

    // The full-window size remembered when entering compact mode, so it can be restored — and persisted — even
    // while the window is collapsed.
    public (double Width, double Height) FullSize => (_fullWidth, _fullHeight);

    // Enter compact mode: remember the full size, narrow to the compact width, then measure the now-compact
    // content (the caller has already hidden the editors and shown the mini surface) and lock the window to that
    // height — min == max, so only horizontal resize is offered.
    public void EnterCompact()
    {
        _fullWidth = _window.Bounds.Width;
        _fullHeight = _window.Bounds.Height;
        Mode = ShellWindowMode.MiniCollapsed;
        _window.SizeToContent = SizeToContent.Manual;
        _window.MaxWidth = ResizeCap;
        _window.Width = CompactWidth;
        LockToHeight(MeasureContentHeight(CompactWidth));
    }

    // Leave compact mode: release the clamp and restore the remembered full size. Bounds is the client area, so
    // the frame decoration is added back when setting the outer Height.
    public void RestoreFull()
    {
        Mode = ShellWindowMode.Full;
        _window.MinHeight = 0;
        _window.MaxHeight = ResizeCap;
        _window.MaxWidth = ResizeCap;
        _window.Width = _fullWidth;
        _window.Height = _fullHeight + DecorationHeight;
    }

    // Re-measure and re-lock the collapsed height once the window has actually laid out at the compact width.
    // EnterCompact measures a beat too early — before that layout pass — so the content (the AI lane's expander
    // row) comes up ~half a button short; running this after a settle tick corrects it, the same way an
    // expand/contract cycle does. No-op unless collapsed.
    public void RemeasureCompact()
    {
        if (Mode == ShellWindowMode.MiniCollapsed)
        {
            LockToHeight(MeasureContentHeight(_window.Bounds.Width));
        }
    }

    // Grow/shrink the compact window as the insight panel opens/closes (explicit height, SizeToContent being a
    // no-op on the mapped window): the open panel unlocks vertical resize, the closed one re-locks to compact.
    public void ToggleInsight(bool open)
    {
        if (open)
        {
            Mode = ShellWindowMode.MiniExpanded;
            _insightPanel.IsVisible = true;
            _insightPanel.Height = _openHeight;
            _window.MinHeight = 0;
            _window.MaxHeight = ResizeCap;
            _window.Height = MeasureContentHeight(_window.Bounds.Width);
        }
        else
        {
            if (_insightPanel.Bounds.Height > 0)
            {
                _openHeight = _insightPanel.Bounds.Height;
            }

            _insightPanel.Height = 0;
            _insightPanel.IsVisible = false;
            Mode = ShellWindowMode.MiniCollapsed;
            LockToHeight(MeasureContentHeight(_window.Bounds.Width));
        }
    }

    // While the insight panel is open, a user drag hands the panel's fixed height to the layout (clear it) so the
    // panel's star row fills the resized window instead of leaving a gap. No-op unless expanded.
    public void OnUserResized()
    {
        if (Mode == ShellWindowMode.MiniExpanded)
        {
            _insightPanel.ClearValue(Layoutable.HeightProperty);
        }
    }

    private void LockToHeight(double height)
    {
        _window.MinHeight = height;
        _window.MaxHeight = height;
        _window.Height = height;
    }

    // The window content's desired outer height at the given width, with whatever is currently visible. The frame
    // decoration is added because X11's Window.Height is the outer (framed) height.
    private double MeasureContentHeight(double width)
    {
        if (_window.Content is not Layoutable root)
        {
            return _window.Bounds.Height;
        }

        root.Measure(new Size(width, double.PositiveInfinity));
        return root.DesiredSize.Height + DecorationHeight;
    }

    private double DecorationHeight =>
        (_window.FrameSize?.Height ?? _window.ClientSize.Height) - _window.ClientSize.Height;
}
