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
        tracker.Tick(isPlaying: true, engineIsSeeking: false);

        Assert.Equal(25f, tracker.SmoothPosition, 2);
    }

    [Fact]
    public void Tick_ClampsAtOneHundred()
    {
        var tracker = Create();
        Play(tracker, TimeSpan.FromSeconds(200));

        Advance(TimeSpan.FromSeconds(500)); // well past the end
        tracker.Tick(isPlaying: true, engineIsSeeking: false);

        Assert.Equal(100f, tracker.SmoothPosition, 2);
    }

    [Fact]
    public void Tick_DoesNotAdvanceWhilePaused()
    {
        var tracker = Create();
        Play(tracker, TimeSpan.FromSeconds(200));
        tracker.PauseSmoothUpdates(true);

        Advance(TimeSpan.FromSeconds(50));
        tracker.Tick(isPlaying: true, engineIsSeeking: false);

        Assert.Equal(0f, tracker.SmoothPosition, 2);
    }

    [Fact]
    public void ApplyLocalSeek_MovesAndFreezesTheBarUntilConfirmed()
    {
        var tracker = Create();
        Play(tracker, TimeSpan.FromSeconds(200));

        tracker.ApplyLocalSeek(50f);
        Assert.Equal(50f, tracker.SmoothPosition, 2);

        // Frozen at the target while awaiting confirmation, even as the clock advances.
        Advance(TimeSpan.FromSeconds(30));
        tracker.Tick(isPlaying: true, engineIsSeeking: false);
        Assert.Equal(50f, tracker.SmoothPosition, 2);
    }

    [Fact]
    public void OnPositionReported_ConfirmsSeekAndResumesExtrapolation()
    {
        var tracker = Create();
        var id = Play(tracker, TimeSpan.FromSeconds(200));
        tracker.ApplyLocalSeek(50f);

        // A report near the target, after the settle window, confirms the seek.
        Advance(TimeSpan.FromMilliseconds(700));
        tracker.OnPositionReported(id, enginePosition: 50f, realDuration: TimeSpan.FromSeconds(200));

        // Extrapolation resumes from the confirmed anchor.
        Advance(TimeSpan.FromSeconds(20)); // +10% of 200s
        tracker.Tick(isPlaying: true, engineIsSeeking: false);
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
        tracker.OnPositionReported(id, enginePosition: 70f, realDuration: TimeSpan.FromSeconds(200));

        // Still awaiting confirmation, so the bar stays frozen at 50.
        tracker.Tick(isPlaying: true, engineIsSeeking: false);
        Assert.Equal(50f, tracker.SmoothPosition, 2);
    }

    [Fact]
    public void OnPositionReported_HoldsABackwardSnapInsideTheSettleWindow()
    {
        var tracker = Create();
        var id = Play(tracker, TimeSpan.FromSeconds(200));
        tracker.ApplyLocalSeek(50f);

        // The engine's first post-seek position can land slightly behind (keyframe snapping) — held.
        Advance(TimeSpan.FromMilliseconds(100));
        tracker.OnPositionReported(id, enginePosition: 48f, realDuration: TimeSpan.FromSeconds(200));

        tracker.Tick(isPlaying: true, engineIsSeeking: false);
        Assert.Equal(50f, tracker.SmoothPosition, 2);
    }

    [Fact]
    public void OnPositionReported_IgnoresAReportForADifferentTrack()
    {
        var tracker = Create();
        Play(tracker, TimeSpan.FromSeconds(200));

        tracker.OnPositionReported(TrackId.Generate(), enginePosition: 90f, realDuration: TimeSpan.FromSeconds(200));

        // No anchor moved; extrapolation from 0 is unaffected.
        Advance(TimeSpan.FromSeconds(50));
        tracker.Tick(isPlaying: true, engineIsSeeking: false);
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
        var crossfade = new CrossfadeSettings { Enabled = true, DurationSeconds = 5 };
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

        tracker.Tick(isPlaying: true, engineIsSeeking: true); // false → true
        tracker.Tick(isPlaying: true, engineIsSeeking: true); // no change
        tracker.Tick(isPlaying: true, engineIsSeeking: false); // true → false

        Assert.Equal(2, seekingChanges);
        Assert.False(tracker.IsSeeking);
    }

    [Fact]
    public void Tick_FreezesTheBarWhileTheEngineIsSeeking()
    {
        var tracker = Create();
        Play(tracker, TimeSpan.FromSeconds(200));

        Advance(TimeSpan.FromSeconds(50));
        tracker.Tick(isPlaying: true, engineIsSeeking: true);

        // The engine is rendering a seek that never went through this tracker — hold, don't march on.
        Assert.Equal(0f, tracker.SmoothPosition, 2);
    }

    [Fact]
    public void OnTrackCleared_ResetsToZero()
    {
        var tracker = Create();
        Play(tracker, TimeSpan.FromSeconds(200));
        Advance(TimeSpan.FromSeconds(50));
        tracker.Tick(isPlaying: true, engineIsSeeking: false);

        tracker.OnTrackCleared();

        Assert.Equal(0f, tracker.SmoothPosition, 2);
        Assert.Equal(TimeSpan.Zero.ToFormattedTime(), tracker.ElapsedTime);
        Assert.Equal(TimeSpan.Zero.ToFormattedTime(), tracker.TotalTime);
    }
}
