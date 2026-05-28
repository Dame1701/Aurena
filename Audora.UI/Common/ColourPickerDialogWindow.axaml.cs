// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace Audora.UI.Common;

public sealed partial class ColourPickerDialogWindow : WindowDialog
{
    public ColourPickerDialogWindow() : this(Colors.CornflowerBlue)
    {
    }

    public ColourPickerDialogWindow(Color initialColor, Action<Color>? onColorChanged = null)
    {
        InitializeComponent();
        ColorPicker.Color = initialColor;
        ColorPicker.ColorChanged += (_, e) => onColorChanged?.Invoke(e.NewColor);
    }

    private void OkButton_Click(object? sender, RoutedEventArgs e)
    {
        Close(ColorPicker.Color);
    }

    private void CancelButton_Click(object? sender, RoutedEventArgs e)
    {
        Close(null);
    }
}