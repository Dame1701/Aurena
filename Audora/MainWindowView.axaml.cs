// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.ComponentModel;
using System.Threading;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Styling;
using ReactiveUI.Avalonia;

namespace Audora;

public partial class MainWindowView : ReactiveWindow<MainWindowViewModel>
{
    public static readonly StyledProperty<double> EditorColumnWidthProperty =
        AvaloniaProperty.Register<MainWindowView, double>(nameof(EditorColumnWidth));

    private const double CollapsedColumnWidth = 65.0;
    private CancellationTokenSource? _animationCts;
    private double _expandedColumnWidth;

    public MainWindowView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    public double EditorColumnWidth
    {
        get => GetValue(EditorColumnWidthProperty);
        set => SetValue(EditorColumnWidthProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == EditorColumnWidthProperty)
        {
            EditorsGrid.ColumnDefinitions[0].Width =
                new GridLength(change.GetNewValue<double>(), GridUnitType.Pixel);
        }
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
            return;

        vm.EditorsHostViewModel.PropertyChanged += OnEditorsHostPropertyChanged;
        EditorColumnWidth = vm.EditorsHostViewModel.SelectedEditorMinWidth;
    }

    private void OnEditorsHostPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
            return;

        if (e.PropertyName == nameof(EditorsHostViewModel.SelectedEditorMinWidth))
        {
            if (!vm.EditorsHostViewModel.IsCollapsed)
                AnimateColumnWidth(vm.EditorsHostViewModel.SelectedEditorMinWidth);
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
                AnimateColumnWidth(editorWidth > 0 ? editorWidth : _expandedColumnWidth);
            }
        }
    }

    private async void AnimateColumnWidth(double targetWidth)
    {
        _animationCts?.Cancel();
        _animationCts = new CancellationTokenSource();

        var startWidth = EditorColumnWidth > 0 ? EditorColumnWidth : targetWidth;

        var animation = new Animation
        {
            Duration = TimeSpan.FromMilliseconds(250),
            Easing = new CubicEaseOut(),
            Children =
            {
                new KeyFrame
                {
                    Cue = new Cue(0d),
                    Setters = { new Setter(EditorColumnWidthProperty, startWidth) }
                },
                new KeyFrame
                {
                    Cue = new Cue(1d),
                    Setters = { new Setter(EditorColumnWidthProperty, targetWidth) }
                }
            }
        };

        try
        {
            await animation.RunAsync(this, _animationCts.Token);
        }
        catch (OperationCanceledException) { }
    }
}
