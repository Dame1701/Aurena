// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Globalization;
using Avalonia.Data.Converters;

namespace Audora.UI.ValueConverters;

public class NullableNumberToStringConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value switch
        {
            decimal d => d.ToString(CultureInfo.CurrentCulture),
            _ => string.Empty
        };
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is string text && decimal.TryParse(text, NumberStyles.Integer, culture, out var parsed))
        {
            return parsed;
        }

        return null;
    }
}
