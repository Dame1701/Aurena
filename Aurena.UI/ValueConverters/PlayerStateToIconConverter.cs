// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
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
        => throw new NotImplementedException();
}