// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Globalization;
using Audora.Core;
using Avalonia.Data;
using Avalonia.Data.Converters;

namespace Audora.ValueConverters;

public class PlayerStateToIconConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is PlayerState state)
        {
            return state switch
            {
                PlayerState.Playing => Material.Icons.MaterialIconKind.Pause,
                PlayerState.Paused => Material.Icons.MaterialIconKind.Play,
                PlayerState.NoMedia => Material.Icons.MaterialIconKind.MusicOff,
                _ => throw new ArgumentOutOfRangeException()
            };
        }

        return new BindingNotification(new InvalidCastException(), BindingErrorType.Error);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}