// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia.Interactivity;
using Avalonia.Media;

namespace Aurena.UI.Common;

internal sealed partial class ColourPickerDialogWindow : WindowDialog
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