// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Configuration;

namespace Aurena.Core.Equaliser;

/// <summary>
///     Maps a track's raw genre tags to an EQ curve: normalise → keyword-match against the preset
///     catalog → combine the matches per the chosen strategy. A later iteration consults user-defined
///     genre→preset bindings first, behind this same interface.
/// </summary>
public interface IGenrePresetResolver
{
    EqualiserAutoResult Resolve(IEnumerable<string> rawGenres, GenreBlendStrategy strategy);
}