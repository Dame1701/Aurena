// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Data.Converters;
using System;
using System.Globalization;
using MusicPlayer.Extensions;

namespace MusicPlayer.ValueConverters;

public class TimeSpanToTrackDurationConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is TimeSpan timeSpan)
        {
            return timeSpan.ToMinutesSeconds();
        }
        
        return TimeSpan.Zero.ToMinutesSeconds();
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
