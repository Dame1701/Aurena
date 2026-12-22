// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Hosts.Scan;

namespace Aurena.Tests.UI;

// Pins the deep-analysis "time left" maths extracted from ScanHubViewModel: seeding a run's baseline,
// waiting for enough measured throughput before extrapolating, the coarse label buckets (sec/min/hr),
// clearing on completion, and — the reason the baseline is carried — measuring a resumed run's rate from
// the resume point rather than being dragged by a prior session's already-done work. A controllable clock
// stands in for wall time so the arithmetic is deterministic.
public sealed class ScanEtaEstimatorTests
{
    private DateTime _now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private ScanEtaEstimator Create() => new(() => _now);

    private void Advance(TimeSpan by) => _now += by;

    [Fact]
    public void First_update_seeds_the_baseline_and_shows_no_estimate_yet()
    {
        var eta = Create();

        eta.Update(0, 100);

        Assert.Equal(string.Empty, eta.Label);
    }

    [Fact]
    public void Before_enough_elapsed_the_label_stays_empty()
    {
        var eta = Create();
        eta.Update(0, 100); // seed at t0

        Advance(TimeSpan.FromSeconds(1)); // below the 2s measuring floor
        eta.Update(10, 100);

        Assert.Equal(string.Empty, eta.Label);
    }

    [Fact]
    public void Once_enough_is_measured_it_extrapolates_a_minutes_estimate()
    {
        var eta = Create();
        eta.Update(0, 130); // seed

        Advance(TimeSpan.FromSeconds(10)); // 10 tracks in 10s ⇒ 1 s/track
        eta.Update(10, 130); // 120 remaining ⇒ 120s

        Assert.Equal("~2 min left", eta.Label);
    }

    [Fact]
    public void A_short_remaining_time_rounds_up_into_five_second_buckets()
    {
        var eta = Create();
        eta.Update(0, 20); // seed

        Advance(TimeSpan.FromSeconds(4)); // 10 tracks in 4s ⇒ 0.4 s/track
        eta.Update(10, 20); // 10 remaining ⇒ 4s ⇒ 5s bucket

        Assert.Equal("~5 sec left", eta.Label);
    }

    [Fact]
    public void A_long_remaining_time_reads_in_hours_and_minutes()
    {
        var eta = Create();
        eta.Update(0, 10000); // seed

        Advance(TimeSpan.FromSeconds(1000)); // 1000 tracks in 1000s ⇒ 1 s/track
        eta.Update(1000, 10000); // 9000 remaining ⇒ 9000s ⇒ 2h30m

        Assert.Equal("~2 hr 30 min left", eta.Label);
    }

    [Fact]
    public void When_nothing_remains_the_label_is_cleared()
    {
        var eta = Create();
        eta.Update(0, 100); // seed
        Advance(TimeSpan.FromSeconds(10));
        eta.Update(20, 100); // shows an estimate
        Assert.Equal("~40 sec left", eta.Label);

        eta.Update(100, 100); // phase finished

        Assert.Equal(string.Empty, eta.Label);
    }

    [Fact]
    public void Reset_reseeds_so_throughput_is_measured_from_the_new_baseline()
    {
        var eta = Create();
        eta.Update(0, 100);
        Advance(TimeSpan.FromSeconds(10));
        eta.Update(10, 100); // an estimate off the first baseline

        eta.Reset();
        Assert.Equal(string.Empty, eta.Label);

        eta.Update(10, 100); // reseeds baseline at 10
        Advance(TimeSpan.FromSeconds(10)); // 10 more tracks in 10s ⇒ 1 s/track
        eta.Update(20, 100); // 80 remaining ⇒ 80s ⇒ ~1 min

        // Measured from the post-reset baseline (10 done in 10s), not the original zero — otherwise the rate
        // would be 20-in-20s and the label would differ.
        Assert.Equal("~1 min left", eta.Label);
    }

    [Fact]
    public void A_resumed_run_measures_its_rate_from_the_resume_point_not_the_prior_sessions_work()
    {
        var eta = Create();

        // Resume: the first report already sits at 50/100 (a prior session did those 50).
        eta.Update(50, 100); // seed baseline at 50
        Advance(TimeSpan.FromSeconds(10)); // 10 tracks this session in 10s ⇒ 1 s/track
        eta.Update(60, 100); // 40 remaining ⇒ 40s

        // 40s, from this session's rate. If the 50 pre-done tracks were counted toward throughput the rate
        // would look far faster and the estimate would be wrong.
        Assert.Equal("~40 sec left", eta.Label);
    }
}