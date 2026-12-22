// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Equaliser;

/// <summary>The outcome of resolving a track's genres into an auto-mode EQ curve.</summary>
/// <param name="Gains">The curve to apply, in dB per band.</param>
/// <param name="MatchedPresetNames">The presets that fed the curve, best-match first (empty ⇒ Flat).</param>
/// <param name="UnmatchedGenres">
///     Normalised genre tokens that matched no preset — surfaced so the user
///     can see gaps and create a binding for them.
/// </param>
public sealed record EqualiserAutoResult(
    double[] Gains,
    IReadOnlyList<string> MatchedPresetNames,
    IReadOnlyList<string> UnmatchedGenres)
{
    /// <summary>A short human label for the now-applying displays, e.g. "Rock + Electronic/Dance".</summary>
    public string Label => MatchedPresetNames.Count > 0 ? string.Join(" + ", MatchedPresetNames) : "Flat";
}