// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Globalization;
using Avalonia.Data.Converters;

namespace Aurena.UI.ValueConverters;

/// <summary>
///     Coerces a progress total to a usable <c>ProgressBar.Maximum</c> (never below 1). Avalonia's
///     ProgressBar renders a *full* bar whenever <c>Maximum == Minimum</c>, so a not-yet-started scan
///     (total 0, value 0) would otherwise read 100% instead of 0% — clamping the maximum to 1 keeps an
///     unstarted bar empty.
/// </summary>
public class ProgressMaximumConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value is int total ? Math.Max(1, total) : 1;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
