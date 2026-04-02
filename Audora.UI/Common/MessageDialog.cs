// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Material.Icons;
using Material.Icons.Avalonia;

namespace Audora.UI.Common;

public static class MessageDialog
{
    public static async Task ShowAsync(Control owner, string title, string message)
    {
        var parentWindow = TopLevel.GetTopLevel(owner) as Window;
        if (parentWindow is null)
        {
            return;
        }

        var ok = new Button
        {
            Content = "OK",
            HorizontalAlignment = HorizontalAlignment.Right,
            Padding = new Thickness(24, 6),
            MinWidth = 80
        };
        ApplyButtonTheme(ok, "DialogDefaultButtonTheme");

        var dialog = BuildDialog(title, 360, 160, BuildMessageContent(message), ok);
        ok.Click += (_, _) => dialog.Close();

        await dialog.ShowDialog(parentWindow);
    }

    public static async Task<bool> ShowConfirmAsync(Control owner, string title, string message)
    {
        var parentWindow = TopLevel.GetTopLevel(owner) as Window;
        if (parentWindow is null)
        {
            return false;
        }

        var result = false;

        var yes = new Button
        {
            Content = "Yes",
            Padding = new Thickness(24, 6),
            MinWidth = 80
        };
        ApplyButtonTheme(yes, "DialogWarningButtonTheme");

        var no = new Button
        {
            Content = "No",
            Padding = new Thickness(24, 6),
            MinWidth = 80
        };
        ApplyButtonTheme(no, "DialogDefaultButtonTheme");

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Children = { yes, no }
        };

        var body = new Grid
        {
            RowDefinitions = new RowDefinitions("*,Auto")
        };

        var centeredContent = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 14,
            Children =
            {
                new MaterialIcon
                {
                    Kind = MaterialIconKind.Alert,
                    Width = 28,
                    Height = 28,
                    Foreground = new SolidColorBrush(Color.Parse("#FFCC00")),
                    VerticalAlignment = VerticalAlignment.Center
                },
                new TextBlock
                {
                    Text = message,
                    Foreground = new SolidColorBrush(Color.Parse("#CCCCCC")),
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap,
                    VerticalAlignment = VerticalAlignment.Center
                }
            }
        };
        Grid.SetRow(centeredContent, 0);

        var buttonRow = new Border
        {
            Margin = new Thickness(0, 16, 0, 0),
            Child = buttons
        };
        Grid.SetRow(buttonRow, 1);

        body.Children.Add(centeredContent);
        body.Children.Add(buttonRow);

        var dialog = BuildDialog(title, 360, 170, body);
        yes.Click += (_, _) =>
        {
            result = true;
            dialog.Close();
        };
        no.Click += (_, _) => dialog.Close();

        await dialog.ShowDialog(parentWindow);
        return result;
    }

    /// <summary>
    ///     Opens a modal colour-picker dialog using Avalonia's ColorView styled by
    ///     Semi.Avalonia.ColorPicker (ColorPickerSemiTheme must be in Application.Styles).
    ///     Changes are previewed live via <paramref name="onColorChanged" /> as the user picks.
    ///     Returns the confirmed colour on OK, or null on Cancel.
    /// </summary>
    public static async Task<Color?> ShowColourPickerAsync(
        Control owner,
        Color initialColor,
        Action<Color>? onColorChanged = null)
    {
        var parentWindow = TopLevel.GetTopLevel(owner) as Window;
        if (parentWindow is null)
            return null;

        var selected = initialColor;

        var colorView = new ColorView
        {
            Color = initialColor,
            IsAlphaVisible = false
        };

        colorView.ColorChanged += (_, e) =>
        {
            selected = e.NewColor;
            onColorChanged?.Invoke(selected);
        };

        var ok     = new Button { Content = "OK",     Padding = new Thickness(24, 6), MinWidth = 80 };
        var cancel = new Button { Content = "Cancel", Padding = new Thickness(24, 6), MinWidth = 80 };
        ApplyButtonTheme(ok,     "DialogDefaultButtonTheme");
        ApplyButtonTheme(cancel, "DialogDefaultButtonTheme");

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Children = { ok, cancel }
        };

        var confirmed = false;
        var dialog = BuildDialog("Choose Accent Colour", 480, 500, colorView, buttons);

        ok.Click     += (_, _) => { confirmed = true; dialog.Close(); };
        cancel.Click += (_, _) => dialog.Close();

        await dialog.ShowDialog(parentWindow);
        return confirmed ? selected : null;
    }

    private static TextBlock BuildMessageContent(string message)
    {
        return new TextBlock
        {
            Text = message,
            Foreground = new SolidColorBrush(Color.Parse("#CCCCCC")),
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Top
        };
    }

    private static void ApplyButtonTheme(Button button, string key)
    {
        object? resource = null;
        Application.Current?.TryFindResource(key, ThemeVariant.Default, out resource);
        if (resource is ControlTheme theme)
        {
            button.Theme = theme;
        }
    }

    private static Window BuildDialog(string title, double width, double height, Control content,
        Control? extraDockBottom = null)
    {
        var dock = new DockPanel
        {
            Margin = new Thickness(20),
            LastChildFill = true
        };

        if (extraDockBottom is not null)
        {
            var border = new Border
            {
                Margin = new Thickness(0, 12, 0, 0),
                Child = extraDockBottom
            };
            DockPanel.SetDock(border, Dock.Bottom);
            dock.Children.Add(border);
        }

        dock.Children.Add(content);

        return new Window
        {
            Title = title,
            Width = width,
            Height = height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false,
            Background = new SolidColorBrush(Color.Parse("#1E1E1E")),
            Content = dock
        };
    }
}