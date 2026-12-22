// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Models;

// Combines per-track loudness into the album figures denormalised onto each track row. ReplayGain 2.0's
// album gain is the gain that would bring the *whole album's* integrated loudness to the reference — the
// duration-weighted mean loudness across its tracks, NOT the mean of the track gains. Because each track's
// loudness is (reference − trackGain), the reference cancels, so the album gain depends only on the track
// gains and their durations:
//
//     albumGain = -10 · log10( Σ wᵢ · 10^(-Gᵢ/10) ),   wᵢ = durᵢ / Σ dur
//
// Pure and self-contained so this — the one bit of loudness DSP that isn't GStreamer's — is unit-tested
// without an analyser. A single track yields its own gain (the formula collapses to G).
public static class AlbumLoudness
{
    public static double CombineGainDb(IReadOnlyList<(double TrackGainDb, TimeSpan Duration)> tracks)
    {
        if (tracks.Count == 0)
        {
            return 0.0;
        }

        var totalSeconds = tracks.Sum(t => Math.Max(0.0, t.Duration.TotalSeconds));

        var weightedLinearSum = 0.0;
        foreach (var (gain, duration) in tracks)
        {
            // Fall back to equal weights when durations are unknown/zero, so the album gain is still the
            // energy mean of the tracks rather than a divide-by-zero.
            var weight = totalSeconds > 0
                ? Math.Max(0.0, duration.TotalSeconds) / totalSeconds
                : 1.0 / tracks.Count;
            weightedLinearSum += weight * Math.Pow(10.0, -gain / 10.0);
        }

        return -10.0 * Math.Log10(weightedLinearSum);
    }

    public static double CombinePeak(IReadOnlyList<double> trackPeaks)
        => trackPeaks.Count == 0 ? 0.0 : trackPeaks.Max();
}