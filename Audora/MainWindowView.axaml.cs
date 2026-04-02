// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.ComponentModel;
using System.Threading;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Audora;

public partial class MainWindowView : Window
{
    private CancellationTokenSource? _animationCts;

    public MainWindowView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
            return;

        vm.EditorsHostViewModel.PropertyChanged += OnEditorsHostPropertyChanged;
        EditorsGrid.ColumnDefinitions[0].Width = new GridLength(vm.EditorsHostViewModel.SelectedEditorMinWidth, GridUnitType.Pixel);
    }

    private void OnEditorsHostPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(EditorsHostViewModel.SelectedEditorMinWidth))
            return;

        if (DataContext is MainWindowViewModel vm)
            AnimateColumnWidth(vm.EditorsHostViewModel.SelectedEditorMinWidth);
    }

    private void AnimateColumnWidth(double targetWidth)
    {
        _animationCts?.Cancel();
        _animationCts = new CancellationTokenSource();
        var token = _animationCts.Token;

        var startWidth = EditorsGrid.ColumnDefinitions[0].ActualWidth > 0 ? EditorsGrid.ColumnDefinitions[0].ActualWidth : targetWidth;
        const double durationMs = 250;
        var startTime = DateTime.UtcNow;

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        timer.Tick += (_, _) =>
        {
            if (token.IsCancellationRequested)
            {
                timer.Stop();
                return;
            }

            var t = Math.Min((DateTime.UtcNow - startTime).TotalMilliseconds / durationMs, 1.0);
            var eased = 1.0 - Math.Pow(1.0 - t, 3); // ease-out cubic
            EditorsGrid.ColumnDefinitions[0].Width = new GridLength(startWidth + (targetWidth - startWidth) * eased, GridUnitType.Pixel);

            if (t >= 1.0)
                timer.Stop();
        };

        timer.Start();
    }
}
