// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core.Configuration;

public class EqualizerSettings
{
    public const string SectionName = "Equalizer";

    /// <summary>Number of bands the GStreamer equalizer-10bands element exposes.</summary>
    public const int BandCount = 10;

    public EqualizerMode Mode { get; set; } = EqualizerMode.Manual;

    public GenreBlendStrategy AutoStrategy { get; set; } = GenreBlendStrategy.BlendTop2;

    /// <summary>Name of the preset last chosen in Manual mode, if any (for restoring the dropdown).</summary>
    public string? SelectedPresetName { get; set; }

    // Defaults to empty, NOT new double[BandCount]: the configuration binder *appends* bound array
    // values onto a property's existing default, so a pre-sized default would prepend BandCount zeros
    // to the saved curve (shifting the real gains out of bands 0..9 and leaving the EQ flat on reload).
    /// <summary>The saved manual EQ curve in dB, one entry per band.</summary>
    public double[] ManualGains { get; set; } = [];

    public void Apply(EqualizerMode mode, GenreBlendStrategy autoStrategy, string? selectedPresetName,
        double[] manualGains)
    {
        Mode = mode;
        AutoStrategy = autoStrategy;
        SelectedPresetName = selectedPresetName;
        ManualGains = manualGains;
    }
}
