// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using Aurena.Onboarding;
using Aurena.Themes;
using Aurena.UI.Extensions;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using ReactiveUI;
using ReactiveUI.Avalonia;

namespace Aurena;

public partial class MainWindowView : ReactiveWindow<MainWindowViewModel>
{
    // Fallback collapsed-rail width when the active skin sets none. Skins can widen it (their border padding
    // narrows the strip the icon bar sits in), so the live value comes from the view-model.
    private const double DefaultCollapsedColumnWidth = 62.0;

    // The media column's minimum is a content width, not chrome tied to the control height, so it isn't scaled.
    private const double MediaColumnMinWidth = 250.0;

    // The gap each shell panel keeps toward the central splitter; it eats into the panel's own width, so the
    // editor host's collapsed width is the column width less this.
    private const double PanelSplitterGap = 10.0;

    public static readonly StyledProperty<double> EditorColumnWidthProperty =
        AvaloniaProperty.Register<MainWindowView, double>(nameof(EditorColumnWidth));

    // Which shell grid column the editor panel occupies (0 = left, 2 = right); the collapse animation drives
    // this column's width, so it follows the editor side rather than assuming column 0.
    private int _editorColumnIndex;
    private bool _editorOnRight;

    private double _expandedColumnWidth;

    // The in-place mini transform. The controller owns all window sizing; this view only flips the content (via
    // the view-model's IsMiniMode) and Topmost, and forwards the insight toggle. Created on first use.
    private ShellWindowModeController? _sizing;

    public MainWindowView()
    {
        InitializeComponent();
        // The onboarding overlay renders in this window's ShellOverlays ItemsControl, so its VM→view mapping
        // lives here (mirrors how EditorsHostView registers its editor templates).
        DataTemplates.RegisterTemplate(typeof(OnboardingOverlayViewModel), typeof(OnboardingOverlayView));
        DataContextChanged += OnDataContextChanged;
        Resized += OnResized;
    }

    // The collapsed editor column and its minimum width house the icon bar, whose buttons size to the scaled
    // control-height token, so both scale with the active UI zoom — otherwise the icon bar is clipped at 125%.
    private double CollapsedColumnWidth =>
        ((DataContext as MainWindowViewModel)?.CollapsedEditorWidth ?? DefaultCollapsedColumnWidth)
        * UiScaleService.CurrentScale;

    private static double EditorColumnMinWidth => 55.0 * UiScaleService.CurrentScale;

    public double EditorColumnWidth
    {
        get => GetValue(EditorColumnWidthProperty);
        set => SetValue(EditorColumnWidthProperty, value);
    }

    // For geometry persistence: whether the window is currently in mini mode, and the remembered full-window
    // size (so the full geometry is saved even while collapsed).
    internal bool IsInMiniMode => DataContext is MainWindowViewModel { IsMiniMode: true };

    internal (double Width, double Height) FullSize => _sizing?.FullSize ?? (Bounds.Width, Bounds.Height);

    // While the mini insight panel is open, a user drag hands the panel's fixed height to the layout so it
    // stretches to fill the resized window instead of leaving a gap. No-op outside expanded mini mode.
    private void OnResized(object? sender, WindowResizedEventArgs e)
    {
        if (e.Reason == WindowResizeReason.User)
        {
            _sizing?.OnUserResized();
        }
    }

    private void OnAboutClicked(object? sender, RoutedEventArgs e) =>
        (Application.Current as App)?.ShowAboutWindow();

    // The mini player is now the same window in a compact mode: toggle between full and mini in place. The
    // window itself still snaps size (animating a native window's size fights user resizing); a quick content
    // fade around the switch — out, swap while invisible, back in — softens that snap.
    private void OnMiniPlayerClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            _ = FadeSwitchAsync(vm);
        }
    }

    private async Task FadeSwitchAsync(MainWindowViewModel vm)
    {
        await FadeContentAsync(0.0, 190);
        if (vm.IsMiniMode)
        {
            ExitMini(vm);
        }
        else
        {
            await EnterMiniAsync(vm);
        }

        await FadeContentAsync(1.0, 280);
    }

    // Fades the content root (not the window — window-opacity shows a grey surface on macOS) to the target,
    // using Avalonia's own animation with its real completion signal so the switch happens exactly while the
    // content is invisible.
    private async Task FadeContentAsync(double to, double milliseconds)
    {
        var anim = new Animation
        {
            Duration = TimeSpan.FromMilliseconds(milliseconds),
            Easing = new CubicEaseInOut(),
            FillMode = FillMode.Forward,
            Children =
            {
                new KeyFrame
                {
                    Cue = new Cue(0d),
                    Setters =
                    {
                        new Setter(OpacityProperty, ContentRoot.Opacity)
                    }
                },
                new KeyFrame
                {
                    Cue = new Cue(1d),
                    Setters =
                    {
                        new Setter(OpacityProperty, to)
                    }
                }
            }
        };
        await anim.RunAsync(ContentRoot, CancellationToken.None);
        ContentRoot.Opacity = to;
    }

    // Collapse into the in-place mini player: flip the content, pin it on top, then size it.
    private async Task EnterMiniAsync(MainWindowViewModel vm)
    {
        _sizing ??= CreateSizer();
        vm.IsMiniMode = true;
        Topmost = true;
        await CompactWithSettleAsync();
    }

    // Size the window to the compact mini layout, reliably. EnterCompact measures the compact height before the
    // content has been through a real render cycle, so it comes up ~half a button short (clipping the expander).
    // Reproduce the manual fix that settles it: cycle the insight panel open→closed once, each step after a
    // layout-settle tick, which lands the correct locked height. Shared by the interactive enter (run while the
    // content is faded out) and the startup restore (run before the window is revealed), so the cycle is unseen.
    private async Task CompactWithSettleAsync()
    {
        if (_sizing is null)
        {
            return;
        }

        _sizing.EnterCompact();
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        _sizing.ToggleInsight(true);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        _sizing.ToggleInsight(false);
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

    internal Task FinishMiniRestoreAsync() => CompactWithSettleAsync();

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
            EditorsGrid.ColumnDefinitions[_editorColumnIndex].Width =
                new GridLength(change.GetNewValue<double>(), GridUnitType.Pixel);
        }
    }

    // Places the editor panel on the left or right: swaps which grid column each host occupies (with its
    // matching min-width) and mirrors both the inter-panel margins and the panel's own internal layout, so a
    // skin's editorSide flip is a true mirror. The editor column's width stays animation-driven either side.
    private void ArrangeEditorSide(bool onRight)
    {
        _editorOnRight = onRight;
        _editorColumnIndex = onRight ? 2 : 0;
        var mediaColumnIndex = onRight ? 0 : 2;

        EditorsGrid.ColumnDefinitions[_editorColumnIndex].MinWidth = EditorColumnMinWidth;
        var mediaColumn = EditorsGrid.ColumnDefinitions[mediaColumnIndex];
        mediaColumn.MinWidth = MediaColumnMinWidth;
        mediaColumn.Width = new GridLength(3, GridUnitType.Star);

        Grid.SetColumn(EditorsPanelView, _editorColumnIndex);
        Grid.SetColumn(MediaPluginsPanelView, mediaColumnIndex);

        EditorsPanelView.Margin =
            onRight ? new Thickness(PanelSplitterGap, 0, 0, 0) : new Thickness(0, 0, PanelSplitterGap, 0);
        MediaPluginsPanelView.Margin = MediaPanelMargin(IsEditorCollapsed());
        EditorsPanelView.EditorOnRight = onRight;

        EditorsGrid.ColumnDefinitions[_editorColumnIndex].Width =
            new GridLength(EditorColumnWidth > 0 ? EditorColumnWidth : EditorColumnMinWidth, GridUnitType.Pixel);
    }

    // The media panel keeps a gap toward the central splitter — on its right when the editor is on the right
    // (media on the left), on its left otherwise — and none while the editor is collapsed.
    private Thickness MediaPanelMargin(bool editorCollapsed) =>
        editorCollapsed
            ? default
            : _editorOnRight
                ? new Thickness(0, 0, 10, 0)
                : new Thickness(10, 0, 0, 0);

    private bool IsEditorCollapsed() =>
        DataContext is MainWindowViewModel vm && vm.EditorsHostViewModel.IsCollapsed;

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        var editorsVm = vm.EditorsHostViewModel;
        EditorColumnWidth = editorsVm.SelectedEditorMinWidth;

        var d = new CompositeDisposable();

        // Establish the editor side before the width subscription fires (it reads _editorColumnIndex), and
        // re-arrange whenever a skin flips editorSide at runtime.
        ArrangeEditorSide(vm.EditorOnRight);
        vm.WhenAnyValue(x => x.EditorOnRight)
            .Skip(1)
            .Subscribe(ArrangeEditorSide)
            .DisposeWith(d);

        // Hand the collapsed-rail width to the editor host so it can centre its icon bar in the final strip;
        // re-supplied when a skin changes it (fires immediately with the current value too).
        vm.WhenAnyValue(x => x.CollapsedEditorWidth)
            .Subscribe(_ => EditorsPanelView.CollapsedWidth = CollapsedColumnWidth - PanelSplitterGap)
            .DisposeWith(d);

        var targetWidths = editorsVm.WhenAnyValue(x => x.IsCollapsed)
            .Select(collapsed =>
            {
                if (collapsed)
                {
                    _expandedColumnWidth = EditorsGrid.ColumnDefinitions[_editorColumnIndex].ActualWidth;
                }

                MediaPluginsPanelView.Margin = MediaPanelMargin(collapsed);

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