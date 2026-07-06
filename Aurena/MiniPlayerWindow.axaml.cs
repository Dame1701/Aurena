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

    public MiniPlayerWindow()
    {
        InitializeComponent();
        Resized += OnResized;
    }

    // A user drag switches SizeToContent to Manual and pins the window height. While the insight panel is open,
    // hand it over to the layout by clearing its fixed Height, so the star row stretches the panel to fill the
    // resized window and its Conversation / Command sections grow proportionally with it.
    private void OnResized(object? sender, WindowResizedEventArgs e)
    {
        if (e.Reason == WindowResizeReason.User &&
            DataContext is MiniPlayerViewModel { IsInsightOpen: true })
        {
            InsightPanel.ClearValue(Layoutable.HeightProperty);
        }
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
                // Grow to the last open height (the default, or whatever the user last resized to) by animating
                // the panel's Height; SizeToContent=Height makes the window follow.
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