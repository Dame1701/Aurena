// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Audora.UI.Common;

public sealed class ConfirmationDialog : Window
{
    public ConfirmationDialog(string message)
    {
        Title = "Confirm";
        Width = 420;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SizeToContent = SizeToContent.Height;

        var messageText = new TextBlock
        {
            Text = message,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap
        };

        var yesButton = new Button { Content = "Yes", Width = 80 };
        var noButton  = new Button { Content = "No",  Width = 80, IsDefault = true };

        yesButton.Click += (_, _) => Close(true);
        noButton.Click  += (_, _) => Close(false);

        var buttonRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8
        };
        buttonRow.Children.Add(yesButton);
        buttonRow.Children.Add(noButton);

        var root = new StackPanel { Margin = new Thickness(20), Spacing = 20 };
        root.Children.Add(messageText);
        root.Children.Add(buttonRow);

        Content = root;
    }
}
