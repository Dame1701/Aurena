using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia.Data.Converters;

namespace MusicPlayer.ValueConverters;

public class AddDimensionsConverter : IMultiValueConverter
{
    private double? _lastResult;
    
    public object Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        if (values is [double firstDimension, double secondDimension])
        {
            var result = firstDimension + secondDimension;
            if (result > 0 && result > secondDimension && _lastResult != result)
            {
                _lastResult = result;
                return result;
            }
        }
        return _lastResult ?? 0;
    }
    
    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        => throw new NotImplementedException();
}