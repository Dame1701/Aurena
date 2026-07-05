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
    // The insight panel's open height; the window grows by the same amount (the spacing above the panel is
    // constant, so it's already in the collapsed height).
    private const double PanelHeight = 260;

    // Slightly longer than the panel's Height transition (0.22s), so on close the window shrinks only after
    // the panel has finished collapsing.
    private static readonly TimeSpan PanelAnimation = TimeSpan.FromMilliseconds(240);

    private double _collapsedHeight;

    public MiniPlayerWindow()
    {
        InitializeComponent();
    }

    // SizeToContent fits the height once, on open; from then on the window is Manual and we drive its
    // Height ourselves. Capturing the collapsed height here (panel closed) lets us grow to exactly
    // collapsed + panel and shrink back, with the Window.Height transition tweening the change so the
    // window edge moves in step with the panel's own Height animation.
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        Dispatcher.UIThread.Post(() =>
        {
            var height = Bounds.Height;
            if (height <= 0)
            {
                return;
            }

            _collapsedHeight = height;
            SizeToContent = SizeToContent.Manual;
            MinHeight = height;
            MaxHeight = height + PanelHeight;
            Height = height;
            Diag($"OnOpened windowBounds={Bounds.Height} panelBounds={InsightPanel.Bounds.Height} panelDesired={InsightPanel.DesiredSize.Height} -> collapsed={height}");
        }, DispatcherPriority.Loaded);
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
            DataContext is MiniPlayerViewModel viewModel &&
            _collapsedHeight > 0)
        {
            // Resize the window in ONE step (a mapped X11 window tracks a tweened resize unreliably, but a
            // single resize is fine) and let only the panel's Height animate. On open, grow the window first
            // so the panel has room to reveal into; on close, collapse the panel, then shrink the window once
            // the panel has finished so it never clips the collapsing content.
            var open = viewModel.IsInsightOpen;
            InsightPanel.Height = open ? PanelHeight : 0;

            if (open)
            {
                Height = _collapsedHeight + PanelHeight;
            }
            else
            {
                DispatcherTimer.RunOnce(
                    () =>
                    {
                        if (DataContext is MiniPlayerViewModel current && !current.IsInsightOpen)
                        {
                            Height = _collapsedHeight;
                        }
                    },
                    PanelAnimation);
            }
        }
    }

    private static void Diag(string message)
    {
        try
        {
            System.IO.File.AppendAllText("/tmp/aurena-mini-diag.txt", $"{DateTime.Now:HH:mm:ss.fff} {message}\n");
        }
        catch
        {
            // Diagnostics only — never let logging break the UI.
        }
    }

    // "Back to the full window": App owns the main/mini window swap, so defer to it rather than reaching
    // for the main window from here.
    private void OnRestoreClicked(object? sender, RoutedEventArgs e) =>
        (Application.Current as App)?.RestoreMainWindow();
}
