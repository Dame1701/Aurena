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
        if (value is MediaPluginViewModel pluginInstance && parameter is MediaPluginViewModel param)
        {
            return pluginInstance.Equals(param);
        }
        
        return false;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is true && parameter is MediaPluginViewModel)
        {
            return parameter;
        }
        
        return BindingValue<MediaPluginViewModel>.Unset;
    }
}