// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core.Configuration;

public enum EqualizerMode
{
    /// <summary>Equaliser bypassed — flat response regardless of saved gains.</summary>
    Off,

    /// <summary>Fixed user gains (the saved manual curve or a chosen preset).</summary>
    Manual,

    /// <summary>Gains chosen per track from the playing track's genres.</summary>
    Auto
}
