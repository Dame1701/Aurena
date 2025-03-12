using System;
using System.Globalization;
using Avalonia.Data;
using Avalonia.Data.Converters;

namespace Audora.ValueConverters;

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
        if (value is true && parameter is string param && Enum.TryParse<TEnum>(param, out var result))
        {
            return result;
        }

        return BindingValue<TEnum>.Unset;
    }
}