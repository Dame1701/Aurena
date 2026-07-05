// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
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

    public MiniPlayerWindow()
    {
        InitializeComponent();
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
            // draw the StackPanel's spacing above it, leaving a phantom gap along the bottom edge.
            if (viewModel.IsInsightOpen)
            {
                InsightPanel.IsVisible = true;
                InsightPanel.Height = PanelHeight;
            }
            else
            {
                InsightPanel.Height = 0;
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
