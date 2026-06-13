// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Aurena.UI.Behaviors;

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
            if (!isVisible)
            {
                return;
            }

            // Defer and re-check. Inside a virtualizing list, recycling a container transiently flips
            // IsVisible to its default (true) while the IsVisible binding detaches, before the new
            // item re-asserts false. Focusing on that transient would force a BringIntoView and yank
            // the ScrollViewer to this row mid-scroll. By the next dispatcher frame the flip has
            // settled, so only a genuine, stable show reaches Focus().
            Dispatcher.UIThread.Post(() =>
            {
                if (!control.IsVisible)
                {
                    return;
                }

                control.Focus();
                if (control is TextBox tb)
                {
                    tb.SelectAll();
                }
            }, DispatcherPriority.Background);
        });
    }

    public static void SetFocusOnVisible(AvaloniaObject element, bool value)
    {
        element.SetValue(FocusOnVisibleProperty, value);
    }

    public static bool GetFocusOnVisible(AvaloniaObject element)
    {
        return element.GetValue(FocusOnVisibleProperty);
    }
}