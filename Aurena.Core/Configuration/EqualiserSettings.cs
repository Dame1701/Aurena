// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Configuration;

public class EqualiserSettings
{
    public const string SectionName = "Equalizer";

    /// <summary>Number of bands the GStreamer equalizer-10bands element exposes.</summary>
    public const int BandCount = 10;

    /// <summary>Bypass the equaliser (flat response) without losing the chosen <see cref="Mode" />.</summary>
    public bool Bypassed { get; set; }

    public EqualiserMode Mode { get; set; } = EqualiserMode.Manual;

    public GenreBlendStrategy AutoStrategy { get; set; } = GenreBlendStrategy.BlendTop2;

    // Defaults to empty (not a pre-sized list) for the same configuration-binder reason as ManualGains:
    // the binder appends bound values onto the property's existing default.
    /// <summary>Names of the presets ticked in Manual mode, blended into the curve (empty ⇒ custom).</summary>
    public List<string> SelectedPresetNames { get; set; } = [];

    // Defaults to empty, NOT new double[BandCount]: the configuration binder *appends* bound array
    // values onto a property's existing default, so a pre-sized default would prepend BandCount zeros
    // to the saved curve (shifting the real gains out of bands 0..9 and leaving the EQ flat on reload).
    /// <summary>The saved manual EQ curve in dB, one entry per band.</summary>
    public double[] ManualGains { get; set; } = [];
}