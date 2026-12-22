// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;

namespace Albums.Plugin.Metadata;

// Maps the ReplayGain tags TagLib surfaces (REPLAYGAIN_TRACK_GAIN and friends) onto a Loudness value —
// the "free" import path that lights the loudness badge on scan with zero decoding. Pure and
// self-contained so the mapping (NaN handling, fallbacks, the LUFS derivation) is unit-tested without a
// file or a tag reader.
internal static class LoudnessTags
{
    // ReplayGain 2.0 targets -18 LUFS. The tags store gain *relative to* that target, so the integrated
    // loudness is the target minus the gain — exact given the reference (older RG1 files are assumed to
    // share it here; close enough for the informational tooltip).
    private const double ReplayGain2ReferenceLufs = -18.0;

    // Null when neither gain is present — "no ReplayGain tags", so the track stays unanalysed. A sample
    // peak of 1.0 (full scale, no headroom) is the conservative default when a gain carries no peak, so
    // clip prevention never boosts a peak-less track into clipping. Album figures fall back to the track's.
    public static Loudness? FromReplayGain(
        double trackGainDb, double trackPeak, double albumGainDb, double albumPeak)
    {
        if (double.IsNaN(trackGainDb) && double.IsNaN(albumGainDb))
        {
            return null;
        }

        var trackGain = double.IsNaN(trackGainDb) ? albumGainDb : trackGainDb;
        var albumGain = double.IsNaN(albumGainDb) ? trackGain : albumGainDb;
        var track = double.IsNaN(trackPeak) ? 1.0 : trackPeak;
        var album = double.IsNaN(albumPeak) ? track : albumPeak;

        return new Loudness(
            trackGain, albumGain, track, album,
            ReplayGain2ReferenceLufs - trackGain, ReplayGain2ReferenceLufs, LoudnessOrigin.ReplayGainTag);
    }
}