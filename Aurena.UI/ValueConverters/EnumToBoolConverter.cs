// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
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

    // Display-only: the enum is selected through a command, never written back from the toggle, so two
    // mutually-exclusive toggles can never both read as checked. A two-way binding here was the source of
    // that race (one toggle's write-back failing to un-check the other), so the binding is one-way and
    // this never runs.
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException($"{nameof(EnumToBoolConverter<TEnum>)} is a one-way (display-only) converter.");
}