using System;
using System.Globalization;
using Audora.ViewModels;
using Avalonia.Data;
using Avalonia.Data.Converters;

namespace Audora.ValueConverters;

public class AlbumListSortModeToBoolConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is AlbumListSortMode mode && parameter is string param)
        {
            return mode.ToString() == param;
        }
        
        return false;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is true && parameter is string param)
        {
            return Enum.Parse<AlbumListSortMode>(param);
        }

        return BindingValue<AlbumListSortMode>.Unset;
    }
}
