// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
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