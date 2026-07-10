// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using Aurena.Themes;
using Aurena.UI.Editors;
using Aurena.UI.Extensions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using ReactiveUI;
using ReactiveUI.Avalonia;

namespace Aurena;

public partial class EditorsHostView : ReactiveUserControl<EditorsHostViewModel>
{
    // Above this width the panel is treated as expanded (icon bar hugs its edge); at or below it the panel is
    // collapsed to just the icon bar, which is then centred. Gating on the live width (not just IsCollapsed)
    // keeps the icon bar at its edge until the collapse animation has actually narrowed the panel, so it
    // doesn't jump to the centre of the still-wide panel the instant collapse begins.
    private static double CollapseCentringThreshold => 100.0 * UiScaleService.CurrentScale;

    /// <summary>
    ///     When true the panel mirrors itself so the icon bar hugs the right (outer) window edge and the
    ///     content sits to its left — the counterpart to the shell placing this panel in the right column.
    ///     Driven by the active skin's <c>editorSide</c> via the window view.
    /// </summary>
    public static readonly StyledProperty<bool> EditorOnRightProperty =
        AvaloniaProperty.Register<EditorsHostView, bool>(nameof(EditorOnRight));

    private readonly CompositeDisposable _viewModelSubscriptions = new();
    private bool _onRight;
    private bool _collapsed;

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

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == EditorOnRightProperty)
        {
            ApplyOrientation(change.GetNewValue<bool>());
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

    // When expanded the icon bar sits in its edge column; when the panel has collapsed to just the bar it spans
    // both columns and centres, so it's symmetric in the narrow strip rather than hugging the outer edge.
    private void UpdateIconBarLayout()
    {
        var centred = _collapsed && Bounds.Width > 0 && Bounds.Width <= CollapseCentringThreshold;
        if (centred)
        {
            Grid.SetColumn(IconBarBorder, 0);
            Grid.SetColumnSpan(IconBarBorder, 2);
            IconBarBorder.HorizontalAlignment = HorizontalAlignment.Center;
            ContentBorder.IsHitTestVisible = false;
        }
        else
        {
            Grid.SetColumnSpan(IconBarBorder, 1);
            Grid.SetColumn(IconBarBorder, _onRight ? 1 : 0);
            IconBarBorder.HorizontalAlignment = HorizontalAlignment.Stretch;
            ContentBorder.IsHitTestVisible = true;
        }
    }

    private void RegisterEditorDataTemplates()
    {
        DataTemplates.RegisterTemplate(typeof(SettingsEditorViewModel), typeof(SettingsEditorView));
        DataTemplates.RegisterTemplate(typeof(AudioProcessingEditorViewModel), typeof(AudioProcessingEditorView));
        DataTemplates.RegisterTemplate(typeof(MediaPoolsEditorViewModel), typeof(MediaPoolsEditorView));
        DataTemplates.RegisterTemplate(typeof(ThemesEditorViewModel), typeof(ThemesEditorView));
    }
}
