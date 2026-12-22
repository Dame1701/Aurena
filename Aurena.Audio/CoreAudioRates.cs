// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Audio;

// Turning CoreAudio's answer into a list of rates.
//
// kAudioDevicePropertyAvailableNominalSampleRates reports ranges, not rates, because a device is allowed to
// accept anything between two bounds — a USB interface with an adjustable clock does. Nearly all report
// degenerate ranges instead, one per rate they offer (44100..44100, 48000..48000, and so on), which is what
// Audio MIDI Setup lists. Both shapes are handled here, apart from the platform call, so the arithmetic is
// testable without an audio device.
internal static class CoreAudioRates
{
    /// <summary>
    ///     The rates a device offers, given the ranges it reported and the rates worth considering. A range
    ///     naming a single rate contributes it; a genuine span contributes each candidate that falls inside
    ///     it, because an arbitrary rate between two bounds is no use to a caller choosing one from a list.
    /// </summary>
    internal static IReadOnlyList<int> FromRanges(
        IEnumerable<(double Minimum, double Maximum)> ranges, IReadOnlyList<int> candidates)
    {
        var rates = new SortedSet<int>();

        foreach (var (minimum, maximum) in ranges)
        {
            if (minimum <= 0 || maximum < minimum)
            {
                continue; // a device mid-change, or a range that means nothing
            }

            if (Math.Abs(maximum - minimum) < 1.0)
            {
                rates.Add((int)Math.Round(minimum));
                continue;
            }

            foreach (var candidate in candidates)
            {
                if (candidate >= minimum && candidate <= maximum)
                {
                    rates.Add(candidate);
                }
            }
        }

        return [..rates];
    }
}
