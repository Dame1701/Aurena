// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core.Configuration;

/// <summary>How auto-mode turns a track's matched genre presets into one curve.</summary>
public enum GenreBlendStrategy
{
    /// <summary>Apply the single highest-priority matched preset.</summary>
    FirstMatch,

    /// <summary>Average the two best-matched presets band-by-band.</summary>
    BlendTop2,

    /// <summary>Average every matched preset band-by-band.</summary>
    BlendAll
}
