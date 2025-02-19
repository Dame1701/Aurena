using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia.Data.Converters;

namespace MusicPlayer.ValueConverters;

public class AddDimensionsConverter : IMultiValueConverter
{
    private int? _lastResult;
    
    public object Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        if (values is [double firstDimension, double secondDimension])
        {
            var result = (int)firstDimension + (int)secondDimension;
            
            // Cache last value to prevent infinite layout calls
            if (result > 0 && 
                result > secondDimension && 
                result > firstDimension && 
                _lastResult != result)
            {
                _lastResult = result;
                return result;
            }
        }
        return (double?)_lastResult ?? 0;
    }
    
    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        => throw new NotImplementedException();
}