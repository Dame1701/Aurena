// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Globalization;
using Aurena.Core;
using Avalonia.Data;
using Avalonia.Data.Converters;
using IconPacks.Avalonia.PhosphorIcons;

namespace Aurena.UI.ValueConverters;

internal class PlayerStateToIconConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is PlayerState state)
        {
            return state switch
            {
                PlayerState.Playing => PackIconPhosphorIconsKind.Pause,
                PlayerState.Paused => PackIconPhosphorIconsKind.Play,
                PlayerState.NoMedia => PackIconPhosphorIconsKind.SpeakerSimpleSlash,
                _ => throw new ArgumentOutOfRangeException()
            };
        }

        return new BindingNotification(new InvalidCastException(), BindingErrorType.Error);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}