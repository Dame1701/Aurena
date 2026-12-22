// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;

namespace Albums.Plugin.LoudnessAnalysis;

// Builds the "does this album track still need deep analysis?" predicate from the loudness store, shared by
// the per-album action and the library sweep so both resume the same way. A track needs deep analysis unless
// it is already deep-analysed or terminally Failed (see LoudnessOriginRules.NeedsDeepAnalysis). All album
// tracks share the one AlbumFacetMapper source, so the predicate keys on the track id alone.
internal static class LoudnessResume
{
    public static Func<TrackId, bool> NeedsDeep(ILoudnessService loudnessService)
        => trackId => LoudnessOriginRules.NeedsDeepAnalysis(
            loudnessService.GetLoudness(AlbumFacetMapper.Source, trackId)?.Origin ?? LoudnessOrigin.None,
            loudnessService.GetState(AlbumFacetMapper.Source, trackId));
}