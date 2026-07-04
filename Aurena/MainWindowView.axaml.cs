// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Styling;
using ReactiveUI;
using ReactiveUI.Avalonia;

namespace Aurena;

public partial class MainWindowView : ReactiveWindow<MainWindowViewModel>
{
    private const double CollapsedColumnWidth = 64.0;

    public static readonly StyledProperty<double> EditorColumnWidthProperty =
        AvaloniaProperty.Register<MainWindowView, double>(nameof(EditorColumnWidth));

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

    private void OnAboutClicked(object? sender, RoutedEventArgs e) =>
        (Application.Current as App)?.ShowAboutWindow();

    private void OnMiniPlayerClicked(object? sender, RoutedEventArgs e) =>
        (Application.Current as App)?.ShowMiniPlayer();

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
        {
            return;
        }

        var editorsVm = vm.EditorsHostViewModel;
        EditorColumnWidth = editorsVm.SelectedEditorMinWidth;

        var d = new CompositeDisposable();

        var targetWidths = editorsVm.WhenAnyValue(x => x.IsCollapsed)
            .Select(collapsed =>
            {
                if (collapsed)
                {
                    _expandedColumnWidth = EditorsGrid.ColumnDefinitions[0].ActualWidth;
                }

                MediaPluginsPanelView.Margin = collapsed ? new Thickness(0) : new Thickness(10, 0, 0, 0);

                return collapsed
                    ? CollapsedColumnWidth
                    : editorsVm.SelectedEditorMinWidth > 0
                        ? editorsVm.SelectedEditorMinWidth
                        : _expandedColumnWidth;
            }).Merge(editorsVm.WhenAnyValue(x => x.SelectedEditorMinWidth)
                .Skip(1)
                .Where(_ => !editorsVm.IsCollapsed));

        targetWidths
            .Select(w => Observable.FromAsync(ct => AnimateColumnWidthAsync(w, ct)))
            .Switch()
            .Subscribe()
            .DisposeWith(d);

        DataContextChanged += (_, _) => d.Dispose();
    }

    public async Task FadeInAsync()
    {
        var tcs = new TaskCompletionSource();
        var anim = new Animation
        {
            Duration = TimeSpan.FromMilliseconds(400),
            FillMode = FillMode.Forward,
            Children =
            {
                new KeyFrame
                {
                    Cue = new Cue(0d),
                    Setters =
                    {
                        new Setter(OpacityProperty, 0.0)
                    }
                },
                new KeyFrame
                {
                    Cue = new Cue(1d),
                    Setters =
                    {
                        new Setter(OpacityProperty, 1.0)
                    }
                }
            }
        };
        await anim.RunAsync(this, CancellationToken.None).ContinueWith(_ => tcs.SetResult());
        await tcs.Task;
        Opacity = 1.0;
    }

    private async Task AnimateColumnWidthAsync(double targetWidth, CancellationToken ct)
    {
        var startWidth = EditorColumnWidth > 0 ? EditorColumnWidth : targetWidth;
        var animation = new Animation
        {
            Duration = TimeSpan.FromMilliseconds(400),
            Easing = new CubicEaseOut(),
            FillMode = FillMode.Forward,
            Children =
            {
                new KeyFrame
                {
                    Cue = new Cue(0d),
                    Setters =
                    {
                        new Setter(EditorColumnWidthProperty, startWidth)
                    }
                },
                new KeyFrame
                {
                    Cue = new Cue(1d),
                    Setters =
                    {
                        new Setter(EditorColumnWidthProperty, targetWidth)
                    }
                }
            }
        };

        try
        {
            await animation.RunAsync(this, ct);
            EditorColumnWidth = targetWidth;
        }
        catch (OperationCanceledException)
        {
        }
    }
}