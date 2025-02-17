using System;
using System.Globalization;
using Avalonia.Data;
using Avalonia.Data.Converters;
using MusicPlayer.Models;

namespace MusicPlayer.ValueConverters;

public class PlayerStateToIconConverter : IValueConverter
{
    public static readonly PlayerStateToIconConverter Instance = new();
    
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is PlayerState state)
        {
            return state switch
            {
                PlayerState.Playing => Material.Icons.MaterialIconKind.Play,
                PlayerState.Paused => Material.Icons.MaterialIconKind.Pause,
                PlayerState.Stopped => Material.Icons.MaterialIconKind.Stop,
                PlayerState.Ejected => Material.Icons.MaterialIconKind.Eject,
                PlayerState.Idle => Material.Icons.MaterialIconKind.Eject,
                _ => throw new ArgumentOutOfRangeException()
            };
        }

        return new BindingNotification(new InvalidCastException(), BindingErrorType.Error);
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}