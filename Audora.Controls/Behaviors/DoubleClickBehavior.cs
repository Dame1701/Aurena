// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Avalonia;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using CommunityToolkit.Mvvm.Input;

namespace Audora.Controls.Behaviors;

public class DoubleClickedBehavior : AvaloniaObject
{
    static DoubleClickedBehavior()
    {
        CommandProperty.Changed.AddClassHandler<Interactive>(HandleCommandChanged);
    }
    
    public static readonly AttachedProperty<ICommand> CommandProperty =
        AvaloniaProperty.RegisterAttached<DoubleClickedBehavior, Interactive, ICommand>(
            "Command", new RelayCommand(() => { }), false, BindingMode.OneTime);
    
    public static readonly AttachedProperty<object> CommandParameterProperty = 
        AvaloniaProperty.RegisterAttached<DoubleClickedBehavior, Interactive, object>("CommandParameter");
    
    private static void HandleCommandChanged(Interactive interactElem, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.NewValue is ICommand)
        {
             interactElem.AddHandler(InputElement.DoubleTappedEvent, Handler);
        }
        else
        {
             interactElem.RemoveHandler(InputElement.DoubleTappedEvent, Handler);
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
    {
        return element.GetValue(CommandProperty);
    }
    
    public static void SetCommandParameter(AvaloniaObject element, object parameter)
    {
        element.SetValue(CommandParameterProperty, parameter);
    }
    
    public static object GetCommandParameter(AvaloniaObject element)
    {
        return element.GetValue(CommandParameterProperty);
    }
}
