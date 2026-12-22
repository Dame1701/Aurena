// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Globalization;
using Avalonia.Data.Converters;

namespace AudioTransformation.Plugin.Encoding;

/// <summary>
///     Converts a bitrate integer for display in a ComboBox: 0 is shown as "Disabled",
///     any other value is shown as its numeric string.
/// </summary>
internal class ZeroBitrateToDisabledConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is int i && i == 0 ? "Disabled" : value?.ToString() ?? "Disabled";

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is string s && s == "Disabled" ? 0 : int.TryParse(value?.ToString(), out var i) ? i : 0;
}