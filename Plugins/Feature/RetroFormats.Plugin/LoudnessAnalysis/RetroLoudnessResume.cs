// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using RetroFormats.Plugin.Data.Models;

namespace RetroFormats.Plugin.LoudnessAnalysis;

// Builds the "does this retro subsong still need deep analysis?" predicate from the loudness store — the
// retro counterpart of the album plugin's LoudnessResume. A subsong needs deep analysis unless it is already
// deep-analysed or terminally Failed (see LoudnessOriginRules.NeedsDeepAnalysis). All retro tracks share the
// one RetroTrack.Source, so the predicate keys on the track id alone.
internal static class RetroLoudnessResume
{
    public static Func<TrackId, bool> NeedsDeep(ILoudnessService loudnessService)
        => trackId => LoudnessOriginRules.NeedsDeepAnalysis(
            loudnessService.GetLoudness(RetroTrack.Source, trackId)?.Origin ?? LoudnessOrigin.None,
            loudnessService.GetState(RetroTrack.Source, trackId));
}