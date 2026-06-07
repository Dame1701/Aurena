// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Globalization;
using Avalonia.Controls;
using Avalonia.Data.Converters;

namespace Podcast.Plugin.Converters;

/// <summary>
///     Maps a bool to a Grid row/column length: true → one star (takes its share of the
///     split), false → zero (the row collapses). Used to fold away the search-results pane.
/// </summary>
public sealed class BoolToStarGridLengthConverter : IValueConverter
{
    public static BoolToStarGridLengthConverter Instance { get; } = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value is true ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
