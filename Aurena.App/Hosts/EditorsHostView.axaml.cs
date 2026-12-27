// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using Aurena.UI.Common;
using Aurena.UI.Editors;
using Aurena.UI.Extensions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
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
        // A skin switch changes the frame's padding (it comes from the ornament), which the icon bar mirrors on its content side.
        // Keep the title on the frame's centre line whatever the icon bar, padding or editor side does to the header.
        LayoutUpdated += (_, _) => CentreTitle();

        RootFrame.PropertyChanged += (_, e) =>
        {
            if (e.Property == OrnamentFrame.OrnamentProperty)
            {
                UpdateIconBarLayout();
            }
        };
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
    // the collapse. Its margin (see IconBarPlacement) keeps the same outer inset open or collapsed, so the icons
    // never move sideways; only the content-side margin changes, animated by the XAML transition.
    // A render transform, not a margin, so the shift never feeds back into layout. Only reset when it changes, as
    // this runs after every layout pass.
    private void CentreTitle()
    {
        if (ContentHeaderBorder.TranslatePoint(new Point(ContentHeaderBorder.Bounds.Width / 2.0, 0), RootFrame) is not { } centre)
        {
            return;
        }

        var offset = IconBarPlacement.TitleOffset(RootFrame.Bounds.Width, centre.X);
        if (EditorTitle.RenderTransform is TranslateTransform current && Math.Abs(current.X - offset) < 0.5)
        {
            return;
        }

        EditorTitle.RenderTransform = new TranslateTransform(offset, 0);
    }

    private void UpdateIconBarLayout()
    {
        Grid.SetColumn(IconBarBorder, _onRight ? 1 : 0);

        IconBarBorder.Margin = IconBarPlacement.Margin(
            _collapsed, _onRight, RootFrame.Padding, CollapsedWidth, IconBarBorder.Bounds.Width, RootFrame.OrnamentDepth);
        ContentBorder.IsHitTestVisible = !_collapsed;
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