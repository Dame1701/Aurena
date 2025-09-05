// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Globalization;
using Avalonia;
using Avalonia.Data;
using Avalonia.Data.Converters;

namespace Audora.Controls.MediaPlugins;

public class MediaPluginToBoolConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is IMediaPluginViewModel enumValue && parameter is IMediaPluginViewModel param)
        {
            return enumValue.Equals(param);
        }
        
        return false;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is true && parameter is IMediaPluginViewModel)
        {
            return parameter;
        }
        
        return BindingValue<IMediaPluginViewModel>.Unset;
    }
}