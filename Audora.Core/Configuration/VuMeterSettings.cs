// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Audora.Core.Configuration;

public class VuMeterSettings
{
    public const string SectionName = "VuMeter";

    /// <summary>
    ///     When true, applies a +3 dB/octave rising correction across the 10 frequency
    ///     bands before display, compensating for the natural low-frequency bias of most
    ///     music (pink-noise slope) and giving a more visually balanced spectrum.
    /// </summary>
    public bool PinkNoiseCorrection { get; set; } = false;

    /// <summary>Whether the VU meter overlay is shown behind the equaliser bands.</summary>
    public bool ShowEqVuMeter { get; set; } = true;
}
