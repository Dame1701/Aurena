// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Globalization;
using Aurena.Core.Configuration;
using Aurena.UI.Common;
using Avalonia.Data.Converters;

namespace Aurena.UI.ValueConverters;

// One-way explanations for the output-rate picker's tooltips. Each says what the choice does to the
// hardware, because that is what separates the entries — every one of them plays every file.
//
// The named rates carry what a listener would recognise them by as well. Which rate is "right" is a
// property of the recording, not of the number, and a picker that only showed figures made the reader
// supply that knowledge themselves.
internal sealed class OutputRateDescriptionConverter : IValueConverter
{
    public static readonly OutputRateDescriptionConverter Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not int rate)
        {
            return string.Empty;
        }

        return rate switch
        {
            AudioOutputSettings.FollowDevice =>
                "Everything plays, hi-res included, converted into whatever your device is already set to. "
                + "Changes nothing outside Aurena, and needs no setting up.",
            AudioOutputSettings.FollowPlayingFile =>
                "Switches your device to each track's own rate, so nothing is ever resampled. System-wide, "
                + "and re-opens the device between tracks.",
            // The global consequence leads, because it is the part that is not obvious from a list of
            // numbers and the part a reader would mind having discovered afterwards.
            _ => $"Sets your device to {SampleRateText.Kilohertz(rate)} kHz — system-wide, not just "
                 + $"Aurena.{Familiar(rate)}"
        };
    }

    // What the number is, for the rates that mean something to a listener. Silence for the rest rather than
    // padding: a rate with no story is better left as a rate.
    private static string Familiar(int rate)
        => rate switch
        {
            44100 => " What CDs use, and most music.",
            48000 => " What film, video and most computers use.",
            88200 => " Hi-res, and twice CD rate — so CD material converts into it cleanly.",
            96000 => " The commonest hi-res rate.",
            176400 or 192000 => " Few recordings or devices go this high.",
            _ => string.Empty
        };

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => null;
}
