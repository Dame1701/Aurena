// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia.Interactivity;

namespace Aurena.UI.Common;

// Public: a generic confirm/cancel dialog reused out-of-assembly by plugins (e.g. the Remote plugin's
// certificate-overwrite prompt), alongside the public WindowDialog base.
public sealed partial class ConfirmationDialog : WindowDialog
{
    public ConfirmationDialog() : this("Message text goes here")
    {
    }

    public ConfirmationDialog(string message)
    {
        InitializeComponent();
        MessageText.Text = message;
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