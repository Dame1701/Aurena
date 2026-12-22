// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Streaming;

namespace Aurena.Core;

// One track's loudness measured by analysing its audio: the track-level facts an analyser can produce from
// a single file/stream in isolation. Album gain and peak are NOT here — they depend on the whole album and
// are combined by the caller (see AlbumLoudness) before a final Loudness is stored. Gains are in dB; peak
// is a linear sample peak (≈0..1, may exceed 1).
public sealed record LoudnessMeasurement(
    double TrackGainDb,
    double TrackPeak,
    double IntegratedLufs,
    double ReferenceLufs);

// Measures a track's loudness from its audio (ReplayGain 2.0 / EBU R128) — the deep-analysis path for
// tracks that carry no loudness tags. A cross-assembly seam: the audio layer implements it over GStreamer,
// the analyser workflow node consumes it. Optional, like the transcoder/decodable-source seams — absent
// (no audio backend), deep analysis simply isn't available; absence removes the capability, not correctness.
public interface ILoudnessAnalyser
{
    // Analyses a decodable audio file and returns its track-level loudness, or null when the file cannot be
    // decoded/analysed (a corrupt or unsupported file) — which the caller records as a terminal Failed so a
    // resume never retries it. Throws only for a genuinely fatal condition (no analyser backend), not a bad
    // file; and OperationCanceledException on cancellation.
    Task<LoudnessMeasurement?> AnalyseFileAsync(string filePath, CancellationToken cancellationToken);

    // Analyses raw PCM pulled from a stream, for a track GStreamer cannot decode from a file — a retro tune
    // synthesised on the fly (fed by an IDecodableSourceProvider). Same contract as AnalyseFileAsync: null
    // when the stream yields nothing usable (the caller records Failed), OperationCanceledException on cancel.
    // The stream is consumed but not disposed — the caller owns it (it owns the synthesiser behind it).
    Task<LoudnessMeasurement?> AnalysePcmAsync(PcmStream stream, CancellationToken cancellationToken);
}