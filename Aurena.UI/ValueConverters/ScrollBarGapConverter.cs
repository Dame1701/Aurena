// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;

namespace Aurena.UI.ValueConverters;

/// <summary>
///     Produces a right-side <see cref="Thickness" /> gap that is only present while a
///     <c>ScrollViewer</c>'s content overflows vertically (i.e. while the overlay scrollbar is
///     showing), so scrolled content clears the floating bar without reserving the space when it
///     isn't needed.  Bind to the viewer's <c>Extent</c> and <c>Viewport</c> sizes; the optional
///     <c>ConverterParameter</c> sets the gap width (defaults to 12).
/// </summary>
public class ScrollBarGapConverter : IMultiValueConverter
{
    public object Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        if (values is not [Size extent, Size viewport])
        {
            return new Thickness(0);
        }

        var gap = parameter is string s && double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out var g)
            ? g
            : 12.0;

        // A sub-pixel slack avoids flicker when extent and viewport are nominally equal.
        return extent.Height > viewport.Height + 0.5 ? new Thickness(0, 0, gap, 0) : new Thickness(0);
    }
}
