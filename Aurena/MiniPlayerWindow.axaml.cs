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
    // The insight panel's open height. It animates 0 <-> this via its own Height transition; the window is
    // SizeToContent=Height, so it follows the panel automatically on every animation frame — no manual
    // window resizing needed.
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

    // Avalonia's X11 backend only emits the WM max-size hint when BOTH max dimensions are finite, so an
    // infinite MaxWidth (wanted, for free horizontal resize) suppresses the max-HEIGHT hint too and
    // KWin/XWayland still offers a vertical drag. Cap MaxWidth to a large finite value while the height is
    // locked so the max-height hint goes out; 10000 is far beyond any monitor, so horizontal resize stays
    // effectively unbounded. macOS and Windows apply each axis independently, so this is a no-op there.
    private const double HorizontalResizeCap = 10000;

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
        MaxWidth = HorizontalResizeCap;
    }

    // Release the clamp so the open panel can grow and be resized vertically.
    private void UnlockHeight()
    {
        MinHeight = 0;
        MaxHeight = double.PositiveInfinity;
        MaxWidth = double.PositiveInfinity;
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
        if (e.PropertyName == nameof(MiniPlayerViewModel.IsInsightOpen) &&
            DataContext is MiniPlayerViewModel viewModel)
        {
            // Animate only the panel's height; SizeToContent=Height grows/shrinks the window to match. On
            // open, make it visible first so it takes part in layout and can grow into view. On close, let it
            // shrink, then hide it once the animation finishes — a collapsed-but-visible panel would still
            // draw its top margin, leaving a phantom gap along the bottom edge.
            if (viewModel.IsInsightOpen)
            {
                // Release the height clamp, then grow to the last open height (the default, or whatever the user
                // last resized to) by animating the panel's Height; SizeToContent=Height makes the window follow.
                UnlockHeight();
                InsightPanel.IsVisible = true;
                SizeToContent = SizeToContent.Height;
                InsightPanel.Height = _openHeight;
            }
            else
            {
                // Remember the current (possibly user-resized) height so the next open restores it, then pin it
                // back to a concrete value and animate down to 0 on the next frame. A user resize leaves the
                // height star-driven (NaN); pinning it with the transition still attached would start a
                // NaN-based transition that emits NaN, making the collapse jump — so suppress the transition
                // for the pin, then restore it. Resuming auto-height keeps the window shrinking in step.
                _openHeight = InsightPanel.Bounds.Height;
                var transitions = InsightPanel.Transitions;
                InsightPanel.Transitions = null;
                InsightPanel.Height = _openHeight;
                InsightPanel.Transitions = transitions;
                SizeToContent = SizeToContent.Height;
                Dispatcher.UIThread.Post(() =>
                {
                    if (DataContext is MiniPlayerViewModel current && !current.IsInsightOpen)
                    {
                        InsightPanel.Height = 0;
                    }
                });
                DispatcherTimer.RunOnce(
                    () =>
                    {
                        if (DataContext is MiniPlayerViewModel current && !current.IsInsightOpen)
                        {
                            InsightPanel.IsVisible = false;
                            // Back at the compact size — re-clamp so it's horizontally-resizable only again.
                            LockHeightToCompact();
                        }
                    },
                    PanelCloseDelay);
            }
        }
    }

    // "Back to the full window": App owns the main/mini window swap, so defer to it rather than reaching
    // for the main window from here.
    private void OnRestoreClicked(object? sender, RoutedEventArgs e) =>
        (Application.Current as App)?.RestoreMainWindow();
}