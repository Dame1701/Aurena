// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia.Interactivity;

namespace Aurena.UI.Common;

internal sealed partial class ConfirmMessageDialogWindow : WindowDialog
{
    public ConfirmMessageDialogWindow() : this("Title", "Message text goes here")
    {
    }

    public ConfirmMessageDialogWindow(string title, string message, DialogSeverity severity = DialogSeverity.Warning)
    {
        InitializeComponent();
        Title = title;
        Body.Message = message;
        Body.Severity = severity;
    }

    private void YesButton_Click(object? sender, RoutedEventArgs e)
    {
        Close(true);
    }

    private void NoButton_Click(object? sender, RoutedEventArgs e)
    {
        Close(false);
    }
}