using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Xaml.Interactivity;

namespace MusicPlayer.Behaviors;

public class DoubleClickBehavior : Behavior<ListBoxItem>
{
    public static readonly StyledProperty<ICommand> CommandProperty =
        AvaloniaProperty.Register<DoubleClickBehavior, ICommand>(nameof(Command));

    public ICommand Command
    {
        get => GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    public static readonly StyledProperty<object> CommandParameterProperty =
        AvaloniaProperty.Register<DoubleClickBehavior, object>(nameof(CommandParameter));

    public object CommandParameter
    {
        get => GetValue(CommandParameterProperty);
        set => SetValue(CommandParameterProperty, value);
    }

    protected override void OnAttached()
    {
        base.OnAttached();
        AssociatedObject?.AddHandler(InputElement.DoubleTappedEvent, OnDoubleTapped, RoutingStrategies.Bubble);
    }

    protected override void OnDetaching()
    {
        AssociatedObject?.RemoveHandler(InputElement.DoubleTappedEvent, OnDoubleTapped);

        base.OnDetaching();
    }

    private void OnDoubleTapped(object? sender, RoutedEventArgs e)
    {
        Command.Execute(AssociatedObject?.DataContext);
    }
}