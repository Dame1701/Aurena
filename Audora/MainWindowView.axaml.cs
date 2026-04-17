// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.ComponentModel;
using System.Threading;
using Avalonia.Controls;
using Avalonia.ReactiveUI;
using Avalonia.Threading;

namespace Audora;

public partial class MainWindowView : ReactiveWindow<MainWindowViewModel>
{
    // Icon bar: 45px (5px padding + 35px button + 5px padding)
    // EditorsHostView margin: 10px left + 10px right
    private const double CollapsedColumnWidth = 65.0;

    private CancellationTokenSource? _animationCts;
    private double _expandedColumnWidth;

    public MainWindowView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        vm.EditorsHostViewModel.PropertyChanged += OnEditorsHostPropertyChanged;
        EditorsGrid.ColumnDefinitions[0].Width =
            new GridLength(vm.EditorsHostViewModel.SelectedEditorMinWidth, GridUnitType.Pixel);
    }

    private void OnEditorsHostPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        if (e.PropertyName == nameof(EditorsHostViewModel.SelectedEditorMinWidth))
        {
            if (!vm.EditorsHostViewModel.IsCollapsed)
            {
                AnimateColumnWidth(vm.EditorsHostViewModel.SelectedEditorMinWidth);
            }
        }
        else if (e.PropertyName == nameof(EditorsHostViewModel.IsCollapsed))
        {
            if (vm.EditorsHostViewModel.IsCollapsed)
            {
                _expandedColumnWidth = EditorsGrid.ColumnDefinitions[0].ActualWidth;
                AnimateColumnWidth(CollapsedColumnWidth);
            }
            else
            {
                var editorWidth = vm.EditorsHostViewModel.SelectedEditorMinWidth;
                var targetWidth = editorWidth > 0 ? editorWidth : _expandedColumnWidth;
                AnimateColumnWidth(targetWidth);
            }
        }
    }

    private void AnimateColumnWidth(double targetWidth)
    {
        _animationCts?.Cancel();
        _animationCts = new CancellationTokenSource();
        var token = _animationCts.Token;

        var startWidth = EditorsGrid.ColumnDefinitions[0].ActualWidth > 0
            ? EditorsGrid.ColumnDefinitions[0].ActualWidth
            : targetWidth;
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
            EditorsGrid.ColumnDefinitions[0].Width =
                new GridLength(startWidth + (targetWidth - startWidth) * eased, GridUnitType.Pixel);

            if (t >= 1.0)
            {
                timer.Stop();
            }
        };

        timer.Start();
    }
}