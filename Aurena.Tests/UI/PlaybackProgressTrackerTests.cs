// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Configuration;
using Aurena.Core.Extensions;
using Aurena.Core.TypedIds;
using Aurena.UI.Common;

namespace Aurena.Tests.UI;

// The progress subsystem lifted out of PlayerTransportViewModel: time-anchored extrapolation, the seek
// settle-window with echo suppression, and crossfade UI-vs-real duration conversion. A controllable clock
// makes the maths deterministic without the bus, dispatcher or a running timer.
public sealed class PlaybackProgressTrackerTests
{
    private DateTime _now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private PlaybackProgressTracker Create(CrossfadeSettings? crossfade = null)
        => new(crossfade ?? new CrossfadeSettings(), () => _now);

    private void Advance(TimeSpan by) => _now += by;

    private static TrackId Play(PlaybackProgressTracker tracker, TimeSpan duration)
    {
        var id = TrackId.Generate();
        tracker.OnTrackChanged(id, duration);
        tracker.OnPlayStateChanged(playing: true);
        return id;
    }

    [Fact]
    public void Tick_ExtrapolatesPositionFromElapsedTime()
    {
        var tracker = Create();
        Play(tracker, TimeSpan.FromSeconds(200));

        Advance(TimeSpan.FromSeconds(50)); // a quarter of a 200s track
        tracker.Tick(true, false);

        Assert.Equal(25f, tracker.SmoothPosition, 2);
    }

    [Fact]
    public void Tick_ClampsAtOneHundred()
    {
        var tracker = Create();
        Play(tracker, TimeSpan.FromSeconds(200));

        Advance(TimeSpan.FromSeconds(500)); // well past the end
        tracker.Tick(true, false);

        Assert.Equal(100f, tracker.SmoothPosition, 2);
    }

    [Fact]
    public void Tick_DoesNotAdvanceWhilePaused()
    {
        var tracker = Create();
        Play(tracker, TimeSpan.FromSeconds(200));
        tracker.PauseSmoothUpdates(true);

        Advance(TimeSpan.FromSeconds(50));
        tracker.Tick(true, false);

        Assert.Equal(0f, tracker.SmoothPosition, 2);
    }

    [Fact]
    public void ApplyLocalSeek_MovesToTheTargetAndPlaysOnFromIt()
    {
        var tracker = Create();
        Play(tracker, TimeSpan.FromSeconds(200));

        tracker.ApplyLocalSeek(50f);
        Assert.Equal(50f, tracker.SmoothPosition, 2);

        // A quick seek (the GStreamer path) resumes playing straight away, and the engine holds its
        // position reports back for half a second afterwards. Freezing the bar until one arrives left it
        // dead in the water and then stepped it forward to catch up; it plays on from the target instead.
        Advance(TimeSpan.FromSeconds(30)); // +15% of a 200s track
        tracker.Tick(true, false);
        Assert.Equal(65f, tracker.SmoothPosition, 2);
    }

    [Fact]
    public void ApplyLocalSeek_FreezesTheBarWhileTheEngineRendersTheSeek()
    {
        var tracker = Create();
        Play(tracker, TimeSpan.FromSeconds(200));

        tracker.ApplyLocalSeek(50f);

        // A slow seek (SID re-running emulation up to the target) plays no audio while it calculates, so
        // anything extrapolated here would have to be taken back. Hold at the target until it lands.
        Advance(TimeSpan.FromSeconds(30));
        tracker.Tick(true, true);
        Assert.Equal(50f, tracker.SmoothPosition, 2);
    }

    [Fact]
    public void OnPositionReported_GlidesASmallCorrectionInsteadOfSteppingTheBar()
    {
        var tracker = Create();
        var id = Play(tracker, TimeSpan.FromSeconds(200));

        Advance(TimeSpan.FromSeconds(10)); // the bar is drawn at 5%
        tracker.Tick(true, false);
        Assert.Equal(5f, tracker.SmoothPosition, 2);

        // The engine confirms a position a second ahead of where the bar is drawn (reports are throttled,
        // and a seek costs the pipeline a flush). Adopting it outright is the visible jump.
        tracker.OnPositionReported(id, 5.5f, TimeSpan.FromSeconds(200));
        tracker.Tick(true, false);
        Assert.Equal(5f, tracker.SmoothPosition, 2);

        // It is absorbed over the next few frames instead: after the glide the bar is back on the truth
        // (5.5% confirmed + 400ms of play = 5.7%), having got there without a step.
        Advance(TimeSpan.FromMilliseconds(200));
        tracker.Tick(true, false);
        Assert.InRange(tracker.SmoothPosition, 5.3f, 5.5f);

        Advance(TimeSpan.FromMilliseconds(200));
        tracker.Tick(true, false);
        Assert.Equal(5.7f, tracker.SmoothPosition, 2);
    }

    [Fact]
    public void OnPositionReported_ConfirmsSeekAndResumesExtrapolation()
    {
        var tracker = Create();
        var id = Play(tracker, TimeSpan.FromSeconds(200));
        tracker.ApplyLocalSeek(50f);

        // A report near the target, after the settle window, confirms the seek.
        Advance(TimeSpan.FromMilliseconds(700));
        tracker.OnPositionReported(id, 50f, TimeSpan.FromSeconds(200));

        // Extrapolation resumes from the confirmed anchor.
        Advance(TimeSpan.FromSeconds(20)); // +10% of 200s
        tracker.Tick(true, false);
        Assert.Equal(60f, tracker.SmoothPosition, 2);
    }

    [Fact]
    public void OnPositionReported_HoldsAStaleForwardJumpInsideTheSettleWindow()
    {
        var tracker = Create();
        var id = Play(tracker, TimeSpan.FromSeconds(200));
        tracker.ApplyLocalSeek(50f);

        // A big forward jump (>5% past the target) arriving inside the 600ms window is a stale
        // pre-seek leak — the bar must hold at the target, not jump to it.
        Advance(TimeSpan.FromMilliseconds(100));
        tracker.OnPositionReported(id, 70f, TimeSpan.FromSeconds(200));

        // The stale 70 was not adopted: the bar is still playing on from the target it was given.
        tracker.Tick(true, false);
        Assert.InRange(tracker.SmoothPosition, 50f, 50.1f);
    }

    [Fact]
    public void OnPositionReported_HoldsABackwardSnapInsideTheSettleWindow()
    {
        var tracker = Create();
        var id = Play(tracker, TimeSpan.FromSeconds(200));
        tracker.ApplyLocalSeek(50f);

        // The engine's first post-seek position can land slightly behind (keyframe snapping) — held.
        Advance(TimeSpan.FromMilliseconds(100));
        tracker.OnPositionReported(id, 48f, TimeSpan.FromSeconds(200));

        tracker.Tick(true, false);
        Assert.InRange(tracker.SmoothPosition, 50f, 50.1f);
    }

    [Fact]
    public void OnPositionReported_IgnoresAReportForADifferentTrack()
    {
        var tracker = Create();
        Play(tracker, TimeSpan.FromSeconds(200));

        tracker.OnPositionReported(TrackId.Generate(), 90f, TimeSpan.FromSeconds(200));

        // No anchor moved; extrapolation from 0 is unaffected.
        Advance(TimeSpan.FromSeconds(50));
        tracker.Tick(true, false);
        Assert.Equal(25f, tracker.SmoothPosition, 2);
    }

    [Fact]
    public void OnSeekRequestedElsewhere_MovesTheBarToTheTarget()
    {
        var tracker = Create();
        Play(tracker, TimeSpan.FromSeconds(200));

        tracker.OnSeekRequestedElsewhere(25f);

        Assert.Equal(25f, tracker.SmoothPosition, 2);
    }

    [Fact]
    public void OnSeekRequestedElsewhere_IgnoresOurOwnEcho()
    {
        var tracker = Create();
        Play(tracker, TimeSpan.FromSeconds(200));
        tracker.ApplyLocalSeek(50f);

        var seekingRaised = false;
        tracker.PositionChanged += () => seekingRaised = true;

        // The echo of our own local seek (same target, still awaiting confirmation) is a no-op.
        tracker.OnSeekRequestedElsewhere(50f);

        Assert.False(seekingRaised);
        Assert.Equal(50f, tracker.SmoothPosition, 2);
    }

    [Fact]
    public void CrossfadeEnabled_ShortensTheUiDurationAndRemapsSeekToRealTime()
    {
        // 100s track, 5s fade → UI duration is 95s; the bar reaches 100% when the fade starts.
        var crossfade = new CrossfadeSettings
        {
            Enabled = true,
            DurationSeconds = 5
        };
        var tracker = Create(crossfade);
        Play(tracker, TimeSpan.FromSeconds(100));

        Assert.Equal(TimeSpan.FromSeconds(95).ToFormattedTime(), tracker.TotalTime);

        // A scrub to 100% UI maps to 95% of the real 100s track.
        Assert.Equal(95f, tracker.ToEnginePosition(100f), 2);
    }

    [Fact]
    public void CrossfadeDisabled_LeavesDurationAndSeekMappingUntouched()
    {
        var tracker = Create();
        Play(tracker, TimeSpan.FromSeconds(100));

        Assert.Equal(TimeSpan.FromSeconds(100).ToFormattedTime(), tracker.TotalTime);
        Assert.Equal(80f, tracker.ToEnginePosition(80f), 2);
    }

    [Fact]
    public void Tick_RaisesSeekingChangedOnlyWhenTheFlagFlips()
    {
        var tracker = Create();
        Play(tracker, TimeSpan.FromSeconds(200));

        var seekingChanges = 0;
        tracker.SeekingChanged += () => seekingChanges++;

        tracker.Tick(true, true); // false → true
        tracker.Tick(true, true); // no change
        tracker.Tick(true, false); // true → false

        Assert.Equal(2, seekingChanges);
        Assert.False(tracker.IsSeeking);
    }

    [Fact]
    public void Tick_FreezesTheBarWhileTheEngineIsSeeking()
    {
        var tracker = Create();
        Play(tracker, TimeSpan.FromSeconds(200));

        Advance(TimeSpan.FromSeconds(50));
        tracker.Tick(true, true);

        // The engine is rendering a seek that never went through this tracker — hold, don't march on.
        Assert.Equal(0f, tracker.SmoothPosition, 2);
    }

    [Fact]
    public void SeekFreeze_DoesNotBankThePlaybackTimeItHeldTheBarStill()
    {
        var tracker = Create();
        Play(tracker, TimeSpan.FromSeconds(200));

        // Playing along, then a scrub to the halfway mark.
        Advance(TimeSpan.FromSeconds(50));
        tracker.Tick(true, false);
        tracker.ApplyLocalSeek(50f);

        // A retro engine renders the seek by re-running emulation to the target, which takes seconds.
        // The bar is frozen throughout — and must not treat that wall-clock as playback.
        for (var i = 0; i < 180; i++)
        {
            Advance(TimeSpan.FromMilliseconds(1000.0 / 60));
            tracker.Tick(true, true);
        }

        Assert.Equal(50f, tracker.SmoothPosition, 2);

        // The frame the freeze lifts must resume from the target, not leap forward by the 3s spent seeking.
        Advance(TimeSpan.FromMilliseconds(1000.0 / 60));
        tracker.Tick(true, false);

        Assert.Equal(50f, tracker.SmoothPosition, 1);
    }

    [Fact]
    public void SeekFreeze_LandsTheEnginesConfirmationWithoutSteppingBackwards()
    {
        var tracker = Create();
        var id = Play(tracker, TimeSpan.FromSeconds(200));

        tracker.ApplyLocalSeek(50f);

        for (var i = 0; i < 180; i++)
        {
            Advance(TimeSpan.FromMilliseconds(1000.0 / 60));
            tracker.Tick(true, true);
        }

        Advance(TimeSpan.FromMilliseconds(1000.0 / 60));
        tracker.Tick(true, false);
        var atThaw = tracker.SmoothPosition;

        // The engine restarts playback at the target, so its first report is the target — which must
        // not drag the bar backwards from where the thaw left it.
        tracker.OnPositionReported(id, 50f, TimeSpan.FromSeconds(200));
        Advance(TimeSpan.FromMilliseconds(1000.0 / 60));
        tracker.Tick(true, false);

        Assert.True(tracker.SmoothPosition >= atThaw,
            $"bar stepped back from {atThaw} to {tracker.SmoothPosition} on the post-seek confirmation");
    }

    [Fact]
    public void OnTrackCleared_ResetsToZero()
    {
        var tracker = Create();
        Play(tracker, TimeSpan.FromSeconds(200));
        Advance(TimeSpan.FromSeconds(50));
        tracker.Tick(true, false);

        tracker.OnTrackCleared();

        Assert.Equal(0f, tracker.SmoothPosition, 2);
        Assert.Equal(TimeSpan.Zero.ToFormattedTime(), tracker.ElapsedTime);
        Assert.Equal(TimeSpan.Zero.ToFormattedTime(), tracker.TotalTime);
    }
}