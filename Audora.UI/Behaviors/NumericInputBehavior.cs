// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Audora.UI.Behaviors;

public class NumericInputBehavior : AvaloniaObject
{
    public static readonly AttachedProperty<bool> IsEnabledProperty =
        AvaloniaProperty.RegisterAttached<NumericInputBehavior, TextBox, bool>("IsEnabled");

    static NumericInputBehavior()
    {
        IsEnabledProperty.Changed.AddClassHandler<TextBox>(HandleIsEnabledChanged);
    }

    private static void HandleIsEnabledChanged(TextBox textBox, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.NewValue is true)
        {
            textBox.AddHandler(InputElement.TextInputEvent, HandleTextInput, RoutingStrategies.Tunnel);
        }
        else
        {
            textBox.RemoveHandler(InputElement.TextInputEvent, HandleTextInput);
        }
    }

    private static void HandleTextInput(object? sender, TextInputEventArgs e)
    {
        if (!string.IsNullOrEmpty(e.Text) && !e.Text.All(char.IsDigit))
        {
            e.Handled = true;
        }
    }

    public static void SetIsEnabled(AvaloniaObject element, bool value)
    {
        element.SetValue(IsEnabledProperty, value);
    }

    public static bool GetIsEnabled(AvaloniaObject element)
    {
        return element.GetValue(IsEnabledProperty);
    }
}
