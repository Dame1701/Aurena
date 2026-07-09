// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.UI.Editors;
using Aurena.UI.Extensions;
using Avalonia;
using Avalonia.Controls;
using ReactiveUI.Avalonia;

namespace Aurena;

public partial class EditorsHostView : ReactiveUserControl<EditorsHostViewModel>
{
    /// <summary>
    ///     When true the panel mirrors itself so the icon bar hugs the right (outer) window edge and the
    ///     content sits to its left — the counterpart to the shell placing this panel in the right column.
    ///     Driven by the active skin's <c>editorSide</c> via the window view.
    /// </summary>
    public static readonly StyledProperty<bool> EditorOnRightProperty =
        AvaloniaProperty.Register<EditorsHostView, bool>(nameof(EditorOnRight));

    public EditorsHostView()
    {
        InitializeComponent();

        RegisterEditorDataTemplates();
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

    // Mirror the two-column layout: the Auto-width icon bar and the star-width content swap columns, and the
    // divider/rounded corners flip to the opposite edge, so the icon bar always sits on the window's outer side.
    // The divider rides on the content border's icon-bar-facing edge (so it fades with the content on collapse).
    private void ApplyOrientation(bool onRight)
    {
        OrientationGrid.ColumnDefinitions[0].Width = onRight ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
        OrientationGrid.ColumnDefinitions[1].Width = onRight ? GridLength.Auto : new GridLength(1, GridUnitType.Star);

        Grid.SetColumn(IconBarBorder, onRight ? 1 : 0);
        Grid.SetColumn(ContentBorder, onRight ? 0 : 1);

        ContentBorder.BorderThickness = onRight ? new Thickness(0, 0, 1, 0) : new Thickness(1, 0, 0, 0);
        ContentHeaderBorder.CornerRadius = onRight ? new CornerRadius(5, 0, 0, 0) : new CornerRadius(0, 5, 0, 0);
    }

    private void RegisterEditorDataTemplates()
    {
        DataTemplates.RegisterTemplate(typeof(SettingsEditorViewModel), typeof(SettingsEditorView));
        DataTemplates.RegisterTemplate(typeof(AudioProcessingEditorViewModel), typeof(AudioProcessingEditorView));
        DataTemplates.RegisterTemplate(typeof(MediaPoolsEditorViewModel), typeof(MediaPoolsEditorView));
        DataTemplates.RegisterTemplate(typeof(ThemesEditorViewModel), typeof(ThemesEditorView));
    }
}