// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Windows.Input;
using Avalonia;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using ReactiveUI;

namespace Aurena.UI.Behaviors;

public class DoubleClickedBehavior : AvaloniaObject
{
    public static readonly AttachedProperty<ICommand> CommandProperty =
        AvaloniaProperty.RegisterAttached<DoubleClickedBehavior, Interactive, ICommand>(
            "Command", ReactiveCommand.Create(() => { }), false, BindingMode.OneTime);

    public static readonly AttachedProperty<object> CommandParameterProperty =
        AvaloniaProperty.RegisterAttached<DoubleClickedBehavior, Interactive, object>("CommandParameter");

    static DoubleClickedBehavior()
    {
        CommandProperty.Changed.AddClassHandler<Interactive>(HandleCommandChanged);
    }

    private static void HandleCommandChanged(Interactive interactElem, AvaloniaPropertyChangedEventArgs args)
    {
        // Always detach first, then re-attach only when there is a command. The original code only
        // removed on a null new-value, so a command change from one non-null command to another (e.g.
        // the list view is reused and its DataContext repointed to another collection's VM) added a
        // second handler without removing the first — every such change stacked another DoubleTapped
        // subscription, so one physical double-click fired the play command N times. Handler is a shared
        // static method, so its delegate identity matches and RemoveHandler finds the existing one.
        interactElem.RemoveHandler(InputElement.DoubleTappedEvent, Handler);

        if (args.NewValue is ICommand)
        {
            interactElem.AddHandler(InputElement.DoubleTappedEvent, Handler);
        }

        return;

        static void Handler(object? s, RoutedEventArgs e)
        {
            if (s is not Interactive interactElem)
            {
                return;
            }

            var commandParameter = interactElem.GetValue(CommandParameterProperty);
            var commandValue = interactElem.GetValue(CommandProperty);
            if (commandValue.CanExecute(commandParameter))
            {
                commandValue.Execute(commandParameter);
            }
        }
    }

    public static void SetCommand(AvaloniaObject element, ICommand commandValue)
    {
        element.SetValue(CommandProperty, commandValue);
    }

    public static ICommand GetCommand(AvaloniaObject element)
        => element.GetValue(CommandProperty);

    public static void SetCommandParameter(AvaloniaObject element, object parameter)
    {
        element.SetValue(CommandParameterProperty, parameter);
    }

    public static object GetCommandParameter(AvaloniaObject element)
        => element.GetValue(CommandParameterProperty);
}