// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Hosts.Scan;

// Live "time left" estimate for the deep-analysis phase, extrapolated from a single run's measured
// throughput. Pulled out of ScanHubViewModel so the ETA arithmetic is exercisable with a controllable
// clock, without standing up the whole scan view-model.
//
// The first report of a run seeds the baseline (count + time) and shows no estimate yet; from there the
// estimate is remaining ÷ (tracks done this run ÷ elapsed) — an average from the run's start, which is
// stable and self-correcting. The already-done tracks (a resume baseline) don't count towards the measured
// throughput, so a resumed run isn't dragged by the rate of a previous session.
internal sealed class ScanEtaEstimator(Func<DateTime> clock)
{
    // Below this much measured elapsed we don't extrapolate — too little to mean anything, and a wild
    // number off the first partial tick would just make the label twitch.
    private static readonly TimeSpan MinElapsed = TimeSpan.FromSeconds(2);

    private int _baseline;
    private DateTime? _startedUtc;

    // The current label ("~4 min left", or empty when there is nothing meaningful to show). Recomputed by
    // Update, and left unchanged when a tick is too early to extrapolate so an already-shown estimate does
    // not blank between updates.
    public string Label { get; private set; } = string.Empty;

    // Forget this run's baseline so the next Update reseeds it, and clear the label. Called when a new run
    // starts and when the analysis phase is not the one running.
    public void Reset()
    {
        _startedUtc = null;
        Label = string.Empty;
    }

    // Fold in the latest analysis progress (items completed / total for this run) and refresh Label.
    public void Update(int analysed, int analysedTotal)
    {
        if (_startedUtc is null)
        {
            _startedUtc = clock();
            _baseline = analysed;
            Label = string.Empty;
            return;
        }

        var doneThisRun = analysed - _baseline;
        var remaining = analysedTotal - analysed;
        var elapsed = clock() - _startedUtc.Value;

        // Need some real work measured before an estimate means anything; below that leave the label alone,
        // except that a finished phase (nothing remaining) clears it.
        if (doneThisRun <= 0 || remaining <= 0 || elapsed < MinElapsed)
        {
            if (remaining <= 0)
            {
                Label = string.Empty;
            }

            return;
        }

        var perTrackSeconds = elapsed.TotalSeconds / doneThisRun;
        Label = FormatEta(TimeSpan.FromSeconds(perTrackSeconds * remaining));
    }

    // A coarse, low-jitter "time left" label. Kept deliberately rounded (whole minutes, 5-second buckets) so
    // a jittery per-track rate does not make the number twitch every update.
    private static string FormatEta(TimeSpan eta)
    {
        if (eta <= TimeSpan.Zero)
        {
            return string.Empty;
        }

        if (eta.TotalHours >= 1)
        {
            return $"~{(int)eta.TotalHours} hr {eta.Minutes} min left";
        }

        if (eta.TotalMinutes >= 1)
        {
            return $"~{Math.Max(1, (int)Math.Round(eta.TotalMinutes))} min left";
        }

        var seconds = Math.Max(5, (int)(Math.Ceiling(eta.TotalSeconds / 5.0) * 5));
        return $"~{seconds} sec left";
    }
}