// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Globalization;
using Avalonia.Data;
using Avalonia.Data.Converters;

namespace Audora.UI.ValueConverters;

public abstract class EnumToBoolConverter<TEnum> : IValueConverter where TEnum : struct, Enum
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

        return BindingValue<TEnum>.Unset;
    }
}