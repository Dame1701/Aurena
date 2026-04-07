// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace Audora.UI.Behaviors;

public class FocusWhenVisibleBehavior : AvaloniaObject
{
    public static readonly AttachedProperty<bool> FocusOnVisibleProperty =
        AvaloniaProperty.RegisterAttached<FocusWhenVisibleBehavior, Control, bool>("FocusOnVisible");

    static FocusWhenVisibleBehavior()
    {
        FocusOnVisibleProperty.Changed.AddClassHandler<Control>(HandlePropertyChanged);
    }

    private static void HandlePropertyChanged(Control control, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.NewValue is not true)
        {
            return;
        }

        control.GetObservable(Visual.IsVisibleProperty).Subscribe(isVisible =>
        {
            if (isVisible)
            {
                control.Focus();
                if (control is TextBox tb)
                {
                    tb.SelectAll();
                }
            }
        });
    }

    public static void SetFocusOnVisible(AvaloniaObject element, bool value) =>
        element.SetValue(FocusOnVisibleProperty, value);

    public static bool GetFocusOnVisible(AvaloniaObject element) =>
        element.GetValue(FocusOnVisibleProperty);
}
