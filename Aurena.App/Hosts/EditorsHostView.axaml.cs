// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using Aurena.UI.Editors;
using Aurena.UI.Extensions;
using Avalonia;
using Avalonia.Controls;
using ReactiveUI;
using ReactiveUI.Avalonia;

namespace Aurena;

public partial class EditorsHostView : ReactiveUserControl<EditorsHostViewModel>
{
    /// <summary>
    ///     The width this host itself shrinks to when collapsed (the collapsed column less its inter-panel gap),
    ///     supplied by the shell which owns the collapse animation and the skin-driven width. The icon bar uses
    ///     it to centre in the final narrow strip while it glides in, rather than against the still-wide panel.
    /// </summary>
    public static readonly StyledProperty<double> CollapsedWidthProperty =
        AvaloniaProperty.Register<EditorsHostView, double>(nameof(CollapsedWidth));

    /// <summary>
    ///     When true the panel mirrors itself so the icon bar hugs the right (outer) window edge and the
    ///     content sits to its left — the counterpart to the shell placing this panel in the right column.
    ///     Driven by the active skin's <c>editorSide</c> via the window view.
    /// </summary>
    public static readonly StyledProperty<bool> EditorOnRightProperty =
        AvaloniaProperty.Register<EditorsHostView, bool>(nameof(EditorOnRight));

    private readonly CompositeDisposable _viewModelSubscriptions = new();
    private bool _collapsed;
    private bool _onRight;

    public EditorsHostView()
    {
        InitializeComponent();

        RegisterEditorDataTemplates();
        DataContextChanged += OnDataContextChanged;
        SizeChanged += (_, _) => UpdateIconBarLayout();
    }

    public bool EditorOnRight
    {
        get => GetValue(EditorOnRightProperty);
        set => SetValue(EditorOnRightProperty, value);
    }

    public double CollapsedWidth
    {
        get => GetValue(CollapsedWidthProperty);
        set => SetValue(CollapsedWidthProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == EditorOnRightProperty)
        {
            ApplyOrientation(change.GetNewValue<bool>());
        }
        else if (change.Property == CollapsedWidthProperty)
        {
            UpdateIconBarLayout();
        }
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        _viewModelSubscriptions.Clear();
        if (DataContext is EditorsHostViewModel vm)
        {
            vm.WhenAnyValue(x => x.IsCollapsed)
                .Subscribe(collapsed =>
                {
                    _collapsed = collapsed;
                    UpdateIconBarLayout();
                })
                .DisposeWith(_viewModelSubscriptions);
        }
    }

    // Mirror the two-column layout: the Auto-width icon bar and the star-width content swap columns, and the
    // divider/rounded corners flip to the opposite edge, so the icon bar always sits on the window's outer side.
    // The divider rides on the content border's icon-bar-facing edge (so it fades with the content on collapse).
    private void ApplyOrientation(bool onRight)
    {
        _onRight = onRight;
        OrientationGrid.ColumnDefinitions[0].Width = onRight ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
        OrientationGrid.ColumnDefinitions[1].Width = onRight ? GridLength.Auto : new GridLength(1, GridUnitType.Star);

        Grid.SetColumn(ContentBorder, onRight ? 0 : 1);

        ContentBorder.BorderThickness = onRight ? new Thickness(0, 0, 1, 0) : new Thickness(1, 0, 0, 0);
        ContentHeaderBorder.CornerRadius = onRight ? new CornerRadius(5, 0, 0, 0) : new CornerRadius(0, 5, 0, 0);

        UpdateIconBarLayout();
    }

    // The icon bar stays in its edge (Auto) column throughout — no re-span or re-align, which is what used to
    // make the buttons snap sideways and briefly disturb the panel width as the grid remeasured near the end of
    // the collapse. Instead it glides to the centre of the collapsed strip via a margin (animated by the XAML
    // transition), so it moves smoothly in step with the column-width animation. Expanded → zero margin, i.e.
    // hugging the outer edge exactly as before.
    private void UpdateIconBarLayout()
    {
        Grid.SetColumn(IconBarBorder, _onRight ? 1 : 0);

        var offset = _collapsed ? CollapsedCentringOffset() : 0.0;
        IconBarBorder.Margin = _onRight ? new Thickness(0, 0, offset, 0) : new Thickness(offset, 0, 0, 0);
        ContentBorder.IsHitTestVisible = !_collapsed;
    }

    // The inset that centres the icon bar in the collapsed strip: half the slack between the strip's inner width
    // (this host's collapsed width less the ornament frame's padding — the frame's border is an overlay and
    // reserves no layout, so it doesn't count) and the icon bar's own width.
    private double CollapsedCentringOffset()
    {
        var iconWidth = IconBarBorder.Bounds.Width;
        if (iconWidth <= 0 || CollapsedWidth <= 0)
        {
            return 0.0;
        }

        var padding = RootFrame.Padding.Left + RootFrame.Padding.Right;
        return Math.Max(0.0, (CollapsedWidth - padding - iconWidth) / 2.0);
    }

    private void RegisterEditorDataTemplates()
    {
        DataTemplates.RegisterTemplate(typeof(LibraryEditorViewModel), typeof(LibraryEditorView));
        // The three category-only editors share one list view type; the cache keys by view-model type, so each
        // still gets its own stable instance (see DataTemplatesExtensions).
        DataTemplates.RegisterTemplate(typeof(ConnectivityEditorViewModel), typeof(SettingsSectionListView));
        DataTemplates.RegisterTemplate(typeof(AiEditorViewModel), typeof(SettingsSectionListView));
        DataTemplates.RegisterTemplate(typeof(GeneralEditorViewModel), typeof(SettingsSectionListView));
        DataTemplates.RegisterTemplate(typeof(AudioProcessingEditorViewModel), typeof(AudioProcessingEditorView));
        DataTemplates.RegisterTemplate(typeof(MediaPoolsEditorViewModel), typeof(MediaPoolsEditorView));
        // The media-pool editor's per-kind settings bodies, swapped in by CurrentSettings.
        DataTemplates.RegisterTemplate(typeof(LocalPoolSettingsViewModel), typeof(LocalPoolSettingsView));
        DataTemplates.RegisterTemplate(typeof(SmbPoolSettingsViewModel), typeof(SmbPoolSettingsView));
        DataTemplates.RegisterTemplate(typeof(NfsPoolSettingsViewModel), typeof(NfsPoolSettingsView));
        DataTemplates.RegisterTemplate(typeof(ThemesEditorViewModel), typeof(ThemesEditorView));
    }
}