// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Audora.UI.Common;

public sealed partial class ConfirmMessageDialogWindow : Window
{
    public ConfirmMessageDialogWindow() : this("Title", "Message text goes here")
    {
    }

    public ConfirmMessageDialogWindow(string title, string message)
    {
        InitializeComponent();
        Title = title;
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