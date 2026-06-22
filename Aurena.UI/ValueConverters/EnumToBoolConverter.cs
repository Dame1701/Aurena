// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Globalization;
using Avalonia.Data.Converters;

namespace Aurena.UI.ValueConverters;

internal abstract class EnumToBoolConverter<TEnum> : IValueConverter where TEnum : struct, Enum
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is TEnum enumValue && parameter is TEnum param)
        {
            return enumValue.Equals(param);
        }

        return false;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is true && parameter is TEnum)
        {
            return parameter;
        }

        // Unchecking a toggle reverts to the enum's default (zero) member — e.g. turning off the
        // Shuffle or Repeat toggle returns playback to Normal. Returning Unset here would write
        // nothing back, leaving the source stuck on the previously-checked member.
        return default(TEnum);
    }
}