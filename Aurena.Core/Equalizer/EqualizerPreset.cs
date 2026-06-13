// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core.Equalizer;

/// <summary>
///     A named 10-band EQ curve plus the genre keywords that map to it. Built-in presets are loaded
///     from the bundled JSON catalog; the same shape will later back user-created presets in the DB.
/// </summary>
public sealed class EqualizerPreset
{
    public string Name { get; set; } = string.Empty;

    /// <summary>Gain per band in dB, ordered 31 Hz → 16 kHz (band0 → band9).</summary>
    public double[] Gains { get; set; } = [];

    /// <summary>
    ///     Lowercased keywords/substrings a normalised genre token is matched against. Empty for presets
    ///     (like Flat) that exist only as a manual/fallback choice and are never genre-matched.
    /// </summary>
    public string[] GenreAliases { get; set; } = [];
}
