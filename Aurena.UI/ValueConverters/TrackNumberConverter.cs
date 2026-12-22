// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Globalization;
using Avalonia.Data.Converters;

namespace Aurena.UI.ValueConverters;

// Renders the leading number of a media-list row — an album or retro track number, a playlist position, a
// podcast episode number — as "1.", the way a printed track listing reads. Shared so every list points its
// numbers the same way; the column they sit in is sized once too (TrackNumberColumnWidth).
//
// Two values are deliberately left unpointed: a decimal, because "199.5." reads as a second decimal point
// rather than a full stop, and the dash a podcast shows for an unnumbered episode. Both already end in
// something that isn't a digit, which is the test — a full stop only follows a whole number.
public sealed class TrackNumberConverter : IValueConverter
{
    public static readonly TrackNumberConverter Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var text = value switch
        {
            null => string.Empty,
            string s => s,
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? string.Empty
        };

        return text.Length > 0 && text.All(char.IsAsciiDigit) ? $"{text}." : text;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotImplementedException();
}
