// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Models;

// A single track's measured loudness (ReplayGain 2.0 / EBU R128). The immutable value carried across the
// boundary: the cached view, the transient track-model property, and the bus payload all hold a Loudness
// (never a bare number). Presence means "analysed", absence "unanalysed" — 0 dB gain is a valid result,
// so the value can never itself stand in for "no measurement".
//
// Album gain/peak are denormalised alongside the track figures (Ratings-style simplicity) rather than a
// second album-keyed store. Gains are in dB; peaks are linear sample peaks (≈0..1, may exceed 1).
//
// Origin records how the measurement was obtained (tag read vs deep analysis); it travels with the value so
// a scan can honour precedence (LoudnessOriginRules) and the badge tooltip can name the source.
public sealed record Loudness(
    double TrackGainDb,
    double AlbumGainDb,
    double TrackPeak,
    double AlbumPeak,
    double IntegratedLufs,
    double ReferenceLufs,
    LoudnessOrigin Origin);