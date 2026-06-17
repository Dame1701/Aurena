// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Interactivity;

namespace Aurena.UI.Common;

internal sealed partial class MessageDialogWindow : WindowDialog
{
    public MessageDialogWindow() : this("Title", "Message text goes here")
    {
    }

    public MessageDialogWindow(string title, string message, DialogSeverity severity = DialogSeverity.Info)
    {
        InitializeComponent();
        Title = title;
        Body.Message = message;
        Body.Severity = severity;
    }

    private void OkButton_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }
}