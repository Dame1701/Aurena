// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Threading;

namespace Aurena;

internal partial class MiniPlayerWindow : Window
{
    // The insight panel's open height. On macOS/Windows it animates 0 <-> this via its own Height transition,
    // with SizeToContent=Height growing the window to follow each frame. On Linux (X11/XWayland) that
    // per-frame follow can't work — Avalonia resets SizeToContent to Manual on the first resize echo — so the
    // panel jumps to full height and a single SizeToContent pass snaps the window to fit (see OnOpened).
    private const double PanelHeight = 260;

    // Slightly longer than the panel's own Height transition (0.22s), so we only collapse it out of the
    // layout once it has finished shrinking.
    private static readonly TimeSpan PanelCloseDelay = TimeSpan.FromMilliseconds(240);

    // The panel's current open height. Starts at the default and is refreshed to the actual height on close,
    // so a user resize is remembered and re-opening restores the size they last left it at.
    private double _openHeight = PanelHeight;

    // The compact player's height, captured once it has laid out. While the panel is closed the window is
    // clamped to this (min == max) so it can only be resized horizontally.
    private double _compactHeight;

    // Avalonia's X11 backend only emits the WM max-size hint (PMaxSize) when BOTH max dimensions are
    // finite. We therefore cap maxes to a large finite value instead of PositiveInfinity — 10000 is far
    // beyond any monitor, so resize stays effectively unbounded; macOS and Windows apply each axis
    // independently, so this is a no-op there. Two X11/KWin symptoms this cures:
    //   - Contracted: an infinite MaxWidth would suppress the max-HEIGHT hint too, so KWin keeps offering
    //     a vertical drag. A finite cap lets the fixed max-height hint out and locks vertical resize.
    //   - Expanding: releasing the height to an infinite max emits NO PMaxSize at all, so KWin never
    //     hears the contracted ceiling was lifted and clamps the grow to the old height (crushing the
    //     controls). A finite cap emits a fresh, larger PMaxSize so KWin raises its ceiling and the
    //     window can grow to fit the panel.
    private const double ResizeCap = 10000;

    public MiniPlayerWindow()
    {
        InitializeComponent();
        Opened += OnOpened;
        Resized += OnResized;
    }

    // Once the compact player has laid out, remember its height and — if the panel starts closed — clamp the
    // window to it, so the collapsed player opens horizontally-resizable only.
    private void OnOpened(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(
            () =>
            {
                _compactHeight = Bounds.Height;
                // On Linux (X11/XWayland) the panel must not animate: SizeToContent can't follow an animated
                // grow (it resets to Manual on the first resize echo), so we snap instead. Drop the panel's
                // Height transition so every open/close is a single instant layout pass. macOS/Windows keep it.
                if (OperatingSystem.IsLinux())
                {
                    InsightPanel.Transitions = null;
                }

                if (DataContext is not MiniPlayerViewModel { IsInsightOpen: true })
                {
                    LockHeightToCompact();
                }
            },
            DispatcherPriority.Loaded);

    // While the insight panel is open a user drag stretches it: hand its height to the star-row layout (clear
    // the fixed Height) so it fills the resized window, its Conversation / Command sections growing with it.
    // When the panel is closed the window's height is clamped (see LockHeightToCompact), so a vertical drag is
    // never offered and none reaches here.
    private void OnResized(object? sender, WindowResizedEventArgs e)
    {
        if (e.Reason == WindowResizeReason.User &&
            DataContext is MiniPlayerViewModel { IsInsightOpen: true })
        {
            InsightPanel.ClearValue(Layoutable.HeightProperty);
        }
    }

    // Freeze the window's height (min == max) so the OS won't offer a vertical resize — the collapsed player is
    // horizontally-resizable only, rather than us fighting a vertical drag after the fact.
    private void LockHeightToCompact()
    {
        var height = _compactHeight > 0 ? _compactHeight : Bounds.Height;
        MinHeight = height;
        MaxHeight = height;
        MaxWidth = ResizeCap;
    }

    // Release the clamp so the open panel can grow and be resized vertically.
    private void UnlockHeight()
    {
        MinHeight = 0;
        MaxHeight = ResizeCap;
        MaxWidth = ResizeCap;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is MiniPlayerViewModel viewModel)
        {
            viewModel.PropertyChanged += OnViewModelPropertyChanged;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MiniPlayerViewModel.IsInsightOpen) ||
            DataContext is not MiniPlayerViewModel viewModel)
        {
            return;
        }

        if (viewModel.IsInsightOpen)
        {
            OpenInsightPanel();
        }
        else
        {
            CloseInsightPanel();
        }
    }

    // Release the height clamp, make the panel take part in layout, then grow to the last open height (the
    // default, or whatever the user last resized to) by setting the panel's Height with SizeToContent=Height
    // making the window follow. On macOS/Windows the panel's Height transition animates this smoothly; on
    // Linux the transition is dropped (see OnOpened) so the panel jumps and a single SizeToContent pass snaps
    // the window to fit — the same code, just instant.
    private void OpenInsightPanel()
    {
        UnlockHeight();
        InsightPanel.IsVisible = true;
        SizeToContent = SizeToContent.Height;
        InsightPanel.Height = _openHeight;
    }

    // Remember the current (possibly user-resized) open height so the next open restores it, then collapse.
    private void CloseInsightPanel()
    {
        _openHeight = InsightPanel.Bounds.Height;

        if (OperatingSystem.IsLinux())
        {
            // Snap closed: collapse the panel and re-lock to compact in one pass. LockHeightToCompact pins
            // MinHeight == MaxHeight, which shrinks the window straight back down — no animation, because an
            // animated shrink can't work here either (SizeToContent stops following after the first frame).
            InsightPanel.Height = 0;
            InsightPanel.IsVisible = false;
            LockHeightToCompact();
            return;
        }

        // macOS/Windows: pin the height back to a concrete value, then animate down to 0 on the next frame
        // with SizeToContent following. A user resize leaves the height star-driven (NaN); pinning it with
        // the transition still attached would start a NaN-based transition that emits NaN, making the collapse
        // jump — so suppress the transition for the pin, then restore it. Hide and re-lock once it has
        // finished shrinking — a collapsed-but-visible panel would still draw its top margin, leaving a
        // phantom gap along the bottom edge.
        var transitions = InsightPanel.Transitions;
        InsightPanel.Transitions = null;
        InsightPanel.Height = _openHeight;
        InsightPanel.Transitions = transitions;
        SizeToContent = SizeToContent.Height;
        Dispatcher.UIThread.Post(() =>
        {
            if (DataContext is MiniPlayerViewModel { IsInsightOpen: false })
            {
                InsightPanel.Height = 0;
            }
        });
        DispatcherTimer.RunOnce(
            () =>
            {
                if (DataContext is MiniPlayerViewModel { IsInsightOpen: false })
                {
                    InsightPanel.IsVisible = false;
                    LockHeightToCompact();
                }
            },
            PanelCloseDelay);
    }

    // "Back to the full window": App owns the main/mini window swap, so defer to it rather than reaching
    // for the main window from here.
    private void OnRestoreClicked(object? sender, RoutedEventArgs e) =>
        (Application.Current as App)?.RestoreMainWindow();
}