// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Globalization;
using Aurena.Core.Configuration;
using Avalonia.Data.Converters;

namespace Aurena.UI.ValueConverters;

// One-way display names for the auto-mode strategy dropdown (the enum names read poorly in the UI).
internal sealed class GenreBlendStrategyLabelConverter : IValueConverter
{
    public static readonly GenreBlendStrategyLabelConverter Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value switch
        {
            GenreBlendStrategy.FirstMatch => "Best match only",
            GenreBlendStrategy.BlendTop2 => "Blend top 2 genres",
            GenreBlendStrategy.BlendAll => "Blend all genres",
            _ => value?.ToString() ?? string.Empty
        };
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return null;
    }
}