// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Globalization;
using Avalonia.Data.Converters;

namespace Aurena.UI.ValueConverters;

// True fades in, false fades out. Pass ConverterParameter="Invert" for the other half of a cross-fade — the
// element that yields its space while the flag holds — so one converter drives both sides of the swap rather
// than a near-identical inverse class existing alongside this one.
public class BooleanToOpacityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var invert = parameter is string text && text.Equals("Invert", StringComparison.OrdinalIgnoreCase);
        if (value is bool booleanValue)
        {
            return booleanValue != invert ? 1.0 : 0.0;
        }

        return invert ? 1.0 : 0.0;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotImplementedException();
}