// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia.Controls;
using Avalonia.Media;

namespace Aurena.UI.Common;

public static class MessageDialog
{
    public static async Task ShowAsync(Control owner, string title, string message,
        DialogSeverity severity = DialogSeverity.Info)
    {
        if (TopLevel.GetTopLevel(owner) is not Window parentWindow)
        {
            return;
        }

        await new MessageDialogWindow(title, message, severity).ShowDialog(parentWindow);
    }

    public static async Task<bool> ShowConfirmAsync(Control owner, string title, string message,
        DialogSeverity severity = DialogSeverity.Warning)
    {
        if (TopLevel.GetTopLevel(owner) is not Window parentWindow)
        {
            return false;
        }

        return await new ConfirmMessageDialogWindow(title, message, severity).ShowDialog<bool>(parentWindow);
    }

    /// <summary>
    ///     Opens a modal colour-picker dialog using Avalonia's ColorView styled by
    ///     Semi.Avalonia.ColorPicker (ColorPickerSemiTheme must be in Application.Styles).
    ///     Changes are previewed live via <paramref name="onColorChanged" /> as the user picks.
    ///     Returns the confirmed colour on OK, or null on Cancel.
    /// </summary>
    public static async Task<Color?> ShowColourPickerAsync(
        Control owner, Color initialColor, Action<Color>? onColorChanged = null)
    {
        if (TopLevel.GetTopLevel(owner) is not Window parentWindow)
        {
            return null;
        }

        return await new ColourPickerDialogWindow(initialColor, onColorChanged).ShowDialog<Color?>(parentWindow);
    }
}