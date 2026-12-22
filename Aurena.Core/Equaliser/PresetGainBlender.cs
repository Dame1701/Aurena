// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Configuration;

namespace Aurena.Core.Equaliser;

/// <summary>
///     Combines several presets into one curve by averaging their gains band-by-band. Shared by
///     auto-mode (genre-matched presets) and manual multi-select (presets the user ticked) so both
///     blend identically.
/// </summary>
public static class PresetGainBlender
{
    public static double[] Average(IReadOnlyList<EqualiserPreset> presets)
    {
        var gains = new double[EqualiserSettings.BandCount];
        if (presets.Count == 0)
        {
            return gains;
        }

        foreach (var preset in presets)
        {
            for (var band = 0; band < gains.Length && band < preset.Gains.Length; band++)
            {
                gains[band] += preset.Gains[band];
            }
        }

        for (var band = 0; band < gains.Length; band++)
        {
            gains[band] /= presets.Count;
        }

        return gains;
    }
}