// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Globalization;
using Audora.Core.Extensions;
using Avalonia.Data.Converters;

namespace Audora.UI.ValueConverters;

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