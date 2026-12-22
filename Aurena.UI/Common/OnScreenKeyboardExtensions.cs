// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using IconPacks.Avalonia.PhosphorIcons;

namespace Aurena.UI.Common;

// Puts a keyboard icon inside every TextBox that pops up an OnScreenKeyboard, so a touch-only kiosk can
// type without a physical keyboard. Applied app-wide through one global style (EnableGlobally) — no
// call site changes — and only when EnableGlobally is called (kiosk startup), so desktop TextBoxes
// stay plain. Uses TextBox.InnerRightContent, which renders inside the box and adds no extra layout.
public static class OnScreenKeyboardExtensions
{
    public static readonly AttachedProperty<bool> AttachProperty =
        AvaloniaProperty.RegisterAttached<TextBox, bool>("Attach", typeof(OnScreenKeyboardExtensions));

    static OnScreenKeyboardExtensions()
    {
        AttachProperty.Changed.AddClassHandler<TextBox>((textBox, args) =>
        {
            if (args.GetNewValue<bool>())
            {
                Attach(textBox);
            }
        });
    }

    public static void SetAttach(TextBox target, bool value)
    {
        target.SetValue(AttachProperty, value);
    }

    public static bool GetAttach(TextBox target)
        => target.GetValue(AttachProperty);

    // Adds the global "every TextBox gets a keyboard button" style. Call once at kiosk startup.
    public static void EnableGlobally(Application application)
    {
        var style = new Style(selector => selector.OfType<TextBox>())
        {
            Setters =
            {
                new Setter(AttachProperty, true)
            }
        };

        application.Styles.Add(style);
    }

    private static void Attach(TextBox textBox)
    {
        // Don't displace a TextBox that already uses its inner slot, and skip read-only fields.
        if (textBox.InnerRightContent is not null || textBox.IsReadOnly)
        {
            return;
        }

        var flyout = new Flyout
        {
            Placement = PlacementMode.Bottom,
            Content = new OnScreenKeyboard
            {
                Target = textBox
            }
        };

        var button = new Button
        {
            Content = new AppIcon
            {
                Width = 18,
                Height = 18,
                Kind = PackIconPhosphorIconsKind.Keyboard
            },
            Focusable = false,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            // Left-only padding + a negative right margin cancels the TextBox's inner padding so the
            // icon sits hard against the right edge instead of a character-width in.
            Padding = new Thickness(4, 0, 0, 0),
            Margin = new Thickness(0, 0, -6, 0),
            MinWidth = 0,
            MinHeight = 0,
            VerticalAlignment = VerticalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };

        button.Click += (_, _) => flyout.ShowAt(textBox);
        textBox.InnerRightContent = button;
    }
}