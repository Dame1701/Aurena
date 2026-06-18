// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core.Configuration;

// Bypass is a separate, orthogonal flag (EqualizerSettings.Bypassed) — it overrides the mode with a
// flat response while leaving the chosen mode intact, so it isn't a member here.
public enum EqualizerMode
{
    /// <summary>Fixed user gains (the saved manual curve or a chosen preset).</summary>
    Manual,

    /// <summary>Gains chosen per track from the playing track's genres.</summary>
    Auto
}