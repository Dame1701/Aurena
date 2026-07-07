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

    // The in-place mini transform. The controller owns all window sizing; this view only flips the content (via
    // the view-model's IsMiniMode) and Topmost, and forwards the insight toggle. Created on first use.
    private ShellWindowModeController? _sizing;

    public MainWindowView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Resized += OnResized;
    }

    // While the mini insight panel is open, a user drag hands the panel's fixed height to the layout so it
    // stretches to fill the resized window instead of leaving a gap. No-op outside expanded mini mode.
    private void OnResized(object? sender, WindowResizedEventArgs e)
    {
        if (e.Reason == WindowResizeReason.User)
        {
            _sizing?.OnUserResized();
        }
    }

    public double EditorColumnWidth
    {
        get => GetValue(EditorColumnWidthProperty);
        set => SetValue(EditorColumnWidthProperty, value);
    }

    private void OnAboutClicked(object? sender, RoutedEventArgs e) =>
        (Application.Current as App)?.ShowAboutWindow();

    // The mini player is now the same window in a compact mode: toggle between full and mini in place.
    private void OnMiniPlayerClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        if (vm.IsMiniMode)
        {
            ExitMini(vm);
        }
        else
        {
            EnterMini(vm);
        }
    }

    // Collapse into the in-place mini player: flip the content first (the controller measures the compact
    // layout), then size it and pin it on top.
    private void EnterMini(MainWindowViewModel vm)
    {
        _sizing ??= CreateSizer();
        vm.IsMiniMode = true;
        Topmost = true;
        _sizing.EnterCompact();
    }

    private void ExitMini(MainWindowViewModel vm)
    {
        _sizing?.RestoreFull();
        Topmost = false;
        vm.IsMiniMode = false;
    }

    // Reopen in mini mode on startup, when the window was closed in mini mode — two-phase so a layout pass can
    // run between flipping the content and measuring it. At startup the IsMiniMode -> IsVisible bindings haven't
    // propagated yet, so sizing in one shot would measure the still-visible editors and lock to the wrong
    // height. Both run while the window is at opacity 0, so the collapse isn't visible.
    internal void BeginMiniRestore()
    {
        if (DataContext is MainWindowViewModel { IsMiniMode: false } vm)
        {
            _sizing ??= CreateSizer();
            vm.IsMiniMode = true;
            Topmost = true;
        }
    }

    internal void FinishMiniRestore() => _sizing?.EnterCompact();

    // For geometry persistence: whether the window is currently in mini mode, and the remembered full-window
    // size (so the full geometry is saved even while collapsed).
    internal bool IsInMiniMode => DataContext is MainWindowViewModel { IsMiniMode: true };

    internal (double Width, double Height) FullSize => _sizing?.FullSize ?? (Bounds.Width, Bounds.Height);

    private ShellWindowModeController CreateSizer()
    {
        var sizer = new ShellWindowModeController(this, MiniContent.InsightPanel);
        // The main window snaps (explicit height) rather than following an animation, so drop the panel's Height
        // transition — otherwise the measure would catch it mid-animation and come up short.
        MiniContent.InsightPanel.Transitions = null;
        return sizer;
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

        // In mini mode, opening/closing the insight panel grows/shrinks the window (explicit height, since
        // SizeToContent no-ops on the mapped window). Ignored when not in mini mode or before the first toggle.
        vm.MiniPlayer.WhenAnyValue(x => x.IsInsightOpen)
            .Skip(1)
            .Subscribe(open =>
            {
                if (_sizing is not null && vm.IsMiniMode)
                {
                    _sizing.ToggleInsight(open);
                }
            })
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