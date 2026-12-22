// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Globalization;
using Aurena.Core.MediaLibrary;
using Avalonia;
using Avalonia.Data;
using Avalonia.Data.Converters;

namespace Aurena.UI.ValueConverters;

/// <summary>
///     Paints a scan found-list row's text by its <see cref="MediaScanItemStatus" />: red (SemiColorDanger)
///     for a <see cref="MediaScanItemStatus.Failed" /> row so its error message reads as a failure, amber
///     (SemiColorWarning) for a <see cref="MediaScanItemStatus.Warning" /> row so a skipped-with-caution
///     reason reads as a warning, and the ordinary primary text colour for every other status. Resolves the
///     theme brushes for the current variant so it tracks light/dark like a DynamicResource would.
/// </summary>
public class ScanStatusToForegroundConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var key = value switch
        {
            MediaScanItemStatus.Failed => "SemiColorDanger",
            MediaScanItemStatus.Warning => "SemiColorWarning",
            _ => "SemiColorPrimary"
        };
        var app = Application.Current;
        if (app is not null && app.TryGetResource(key, app.ActualThemeVariant, out var brush))
        {
            return brush!;
        }

        return BindingOperations.DoNothing;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotImplementedException();
}