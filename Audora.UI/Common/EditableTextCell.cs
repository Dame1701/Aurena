// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.UI.Behaviors;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Audora.UI.Common;

public class EditableTextCell : ContentControl
{
    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<EditableTextCell, string?>(
            nameof(Text), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<string?> WatermarkProperty =
        AvaloniaProperty.Register<EditableTextCell, string?>(nameof(Watermark));

    public static readonly StyledProperty<bool> NumericOnlyProperty =
        AvaloniaProperty.Register<EditableTextCell, bool>(nameof(NumericOnly));

    public static readonly StyledProperty<bool> CanEditProperty =
        AvaloniaProperty.Register<EditableTextCell, bool>(nameof(CanEdit), true);

    private TextBlock? _display;
    private TextBox? _editor;
    private bool _isEditing;

    public EditableTextCell()
    {
        Focusable = true;
        Background = Brushes.Transparent;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Center;
        ShowDisplay();
    }

    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public string? Watermark
    {
        get => GetValue(WatermarkProperty);
        set => SetValue(WatermarkProperty, value);
    }

    public bool NumericOnly
    {
        get => GetValue(NumericOnlyProperty);
        set => SetValue(NumericOnlyProperty, value);
    }

    public bool CanEdit
    {
        get => GetValue(CanEditProperty);
        set => SetValue(CanEditProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == TextProperty && !_isEditing)
        {
            UpdateDisplayText();
        }
        else if (change.Property == CanEditProperty)
        {
            Focusable = CanEdit;
        }
        else if (change.Property == IsFocusedProperty && change.GetNewValue<bool>())
        {
            EnterEdit();
        }
        else if (change.Property == DataContextProperty && _isEditing)
        {
            ExitEdit();
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            EnterEdit();
        }
    }

    private void ShowDisplay()
    {
        _display ??= new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(6, 5),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        UpdateDisplayText();
        Content = _display;
    }

    private void UpdateDisplayText()
    {
        if (_display is not null)
        {
            _display.Text = Text;
        }
    }

    private void EnterEdit()
    {
        if (_isEditing || !CanEdit)
        {
            return;
        }

        _isEditing = true;

        if (_editor is null)
        {
            _editor = new TextBox
            {
                MinHeight = 0,
                Padding = new Thickness(6, 5),
                VerticalAlignment = VerticalAlignment.Center
            };
            _editor.Bind(TextBox.TextProperty, new Binding
            {
                Source = this,
                Path = nameof(Text),
                Mode = BindingMode.TwoWay
            });
            _editor.LostFocus += (_, _) => ExitEdit();
            _editor.KeyDown += OnEditorKeyDown;

            if (NumericOnly)
            {
                NumericInputBehavior.SetIsEnabled(_editor, true);
            }
        }

        _editor.PlaceholderText = Watermark;
        Content = _editor;
        _editor.Focus();
        _editor.SelectAll();
    }

    private void ExitEdit()
    {
        if (!_isEditing)
        {
            return;
        }

        _isEditing = false;
        UpdateDisplayText();
        Content = _display;
    }

    private void OnEditorKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Escape)
        {
            e.Handled = true;
            ExitEdit();
        }
    }
}
