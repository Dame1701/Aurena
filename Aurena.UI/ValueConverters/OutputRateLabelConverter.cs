// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Globalization;
using Aurena.Core.Configuration;
using Aurena.UI.Common;
using Avalonia.Data.Converters;

namespace Aurena.UI.ValueConverters;

// One-way names for the output-rate picker. Three shapes in one list, and the wording keeps them apart by
// verb: use what is there, match what plays, or force a rate on the hardware. The two non-rate entries were
// once both "Follow …", which made the most different pair in the list scan as near-synonyms.
//
// Multi-value because the default entry names the rate it currently means — "Use my device's rate
// (44.1 kHz)" — which is a fact about the machine, not about the entry, and changes under the picker as the
// device does.
internal sealed class OutputRateLabelConverter : IMultiValueConverter
{
    public static readonly OutputRateLabelConverter Instance = new();

    public object Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        if (values.Count == 0 || values[0] is not int rate)
        {
            return string.Empty;
        }

        var deviceRate = values.Count > 1 && values[1] is int device ? device : 0;

        return rate switch
        {
            // The rate is only shown where the platform can report one; elsewhere the entry still means
            // exactly what it says, so it simply says less.
            AudioOutputSettings.FollowDevice when deviceRate > 0 =>
                $"Use my device's rate ({SampleRateText.Kilohertz(deviceRate)} kHz)",
            AudioOutputSettings.FollowDevice => "Use my device's rate",
            // The device is the subject on purpose: this is the only entry that moves the hardware on every
            // track, and naming what Aurena follows would hide the thing worth knowing.
            AudioOutputSettings.FollowPlayingFile => "Switch device rate per track",
            < 0 => string.Empty,

            // "Force" because that is what choosing one does: it overrides whatever the device is set to
            // and converts everything into it. True on every platform, though what it costs differs — the
            // tooltip carries that.
            _ => $"Force {SampleRateText.Kilohertz(rate)} kHz"
        };
    }
}
