// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Configuration;
using Aurena.Core.Extensions;
using Aurena.Core.TypedIds;

namespace Aurena.UI.Common;

/// <summary>
///     The self-contained playback-progress subsystem lifted out of <see cref="PlayerTransportViewModel" />:
///     time-anchored 60fps position extrapolation, the seek settle-window with echo suppression, and the
///     crossfade UI-vs-real duration conversion.
///     <para>
///         Deliberately free of the bus, the dispatcher and <c>IAudioPlayService</c>: the owning VM feeds it
///         through method calls (from its own marshalled bus handlers and timer tick) and re-raises the
///         bindable properties in response to <see cref="PositionChanged" /> / <see cref="TimeLabelsChanged" />
///         / <see cref="SeekingChanged" />. Its only dependency is a clock, so the extrapolation and settle-window
///         maths are deterministically unit-testable in isolation.
///     </para>
/// </summary>
internal sealed class PlaybackProgressTracker(CrossfadeSettings crossfadeSettings, Func<DateTime>? utcNow = null)
{
    // A position report this far (in UI %) from the just-requested seek target, arriving inside the
    // settle window, is a stale pre-seek leak rather than a confirmation — hold rather than jump to it.
    private const float SeekStaleForwardThreshold = 5f;

    // A seek-requested echo within this many UI % of the target we just applied is our own local scrub
    // coming back round the bus; ApplyLocalSeek already applied it, so OnSeekRequestedElsewhere ignores it.
    private const float SeekEchoTolerance = 0.01f;

    // A confirmed position this far (in UI %) from where the bar is drawn is a drift to absorb, not a
    // move to make: the bar keeps its own rate and soaks the difference up over CorrectionMs. Anything
    // larger is a real jump (a track change, a seek from elsewhere) and lands immediately.
    private const float MaxGlidedCorrection = 2f;
    private const int CorrectionMs = 400;

    private readonly Func<DateTime> _utcNow = utcNow ?? (() => DateTime.UtcNow);

    // Time-anchored extrapolation: position = _anchorPosition + (now - _anchorTime) * rate
    // This gives frame-rate independent, perfectly smooth playback progress with no lerp lag.
    private float _anchorPosition; // last confirmed position (0–100 in UI space)
    private DateTime _anchorTime; // when _anchorPosition was confirmed

    // True from a seek until the first engine position event confirms it. Its one job is to recognise
    // our own seek coming back round the bus (see OnSeekRequestedElsewhere) — the bar itself is frozen
    // by the engine's IsSeeking, not by this, so a quick seek plays straight on from the target.
    private bool _awaitingSeekConfirmation;

    // The part of a confirmed position the bar has yet to absorb (drawn − confirmed), and when it was
    // taken on. Decays to zero over CorrectionMs so a correction arrives as a rate change, not a step.
    private float _correction;
    private DateTime _correctionTime;

    private int _crossfadeDurationSeconds = crossfadeSettings.DurationSeconds;

    // Crossfade settings — kept in sync via OnCrossfadeSettingsChanged.
    private bool _crossfadeEnabled = crossfadeSettings.Enabled;

    // True from the moment crossfade begins until the first position event from
    // the new track arrives. Used to drive the time label via smooth position
    // (real position events carry the old track's ID during this window).
    private TimeSpan _currentTrackDuration; // UI duration (= real − crossfade window)
    private TrackId _currentTrackId;
    private TimeSpan _currentTrackRealDuration; // actual track duration from the engine
    private long _lastElapsedSeconds = -1; // last whole second rendered into the labels
    private DateTime _lastSeekTime = DateTime.MinValue;
    private float _lastSeekUiPosition;
    private long _lastTotalSeconds = -1;
    private bool _pauseSmoothUpdates;

    // When the engine's seek freeze began, so the wall-clock spent frozen can be discounted from the
    // extrapolation anchor when it lifts. DateTime.MinValue when the bar is not frozen.
    private DateTime _seekFreezeStart = DateTime.MinValue;

    /// <summary>The smooth, extrapolated bar position in UI space (0–100).</summary>
    public float SmoothPosition { get; private set; }

    /// <summary>Elapsed-time label for the current UI position. Placeholder "00:00" before any media loads.</summary>
    public string ElapsedTime { get; private set; } = TimeSpan.Zero.ToFormattedTime();

    /// <summary>Total-time label (the crossfade-shortened UI duration). Placeholder "00:00" before any media loads.</summary>
    public string TotalTime { get; private set; } = TimeSpan.Zero.ToFormattedTime();

    /// <summary>True while the engine is running a slow seek calculation — drives the transport's seeking animation.</summary>
    public bool IsSeeking { get; private set; }

    /// <summary>
    ///     True from the moment a crossfade begins until the first position event from the new track
    ///     arrives. The transport commits an in-flight crossfade before a scrub so the seek lands on the
    ///     incoming pipeline rather than the outgoing one.
    /// </summary>
    public bool IsCrossfadeInProgress { get; private set; }

    /// <summary>Raised when <see cref="SmoothPosition" /> moves.</summary>
    public event Action? PositionChanged;

    /// <summary>Raised when <see cref="ElapsedTime" /> / <see cref="TotalTime" /> change.</summary>
    public event Action? TimeLabelsChanged;

    /// <summary>Raised when <see cref="IsSeeking" /> flips.</summary>
    public event Action? SeekingChanged;

    /// <summary>Pause smooth position updates while the user is dragging the slider.</summary>
    public void PauseSmoothUpdates(bool pause)
    {
        _pauseSmoothUpdates = pause;
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Seek
    // ─────────────────────────────────────────────────────────────────────────

    // Moves the bar (and time label) to a seek target in UI space and re-anchors playback there, so it
    // plays on from the target while the engine catches up. The single place a seek is applied, whatever
    // its source: the local Position setter calls it directly, OnSeekRequestedElsewhere calls it for
    // seeks made elsewhere. A reseek simply re-enters with a new target and the engine cancels the
    // in-flight calc.
    public void ApplyLocalSeek(float uiPosition)
    {
        _lastSeekUiPosition = uiPosition;
        _lastSeekTime = _utcNow();
        _anchorPosition = uiPosition;
        _anchorTime = _utcNow();
        SmoothPosition = uiPosition;
        _correction = 0f; // a deliberate move: land on it exactly, don't glide in from the old position
        _awaitingSeekConfirmation = true;
        UpdateTrackPlayedDuration(uiPosition, _currentTrackDuration);
        PositionChanged?.Invoke();
    }

    // A seek was requested on the play service (carrying the engine-space target). Move the bar to it
    // exactly as a local scrub would — but skip our own echo: ApplyLocalSeek already applied it
    // synchronously, so we only act here on a seek that originated elsewhere (e.g. the Remote Web),
    // where the bar is otherwise left sitting at the old position while the engine renders the seek.
    public void OnSeekRequestedElsewhere(float enginePosition)
    {
        // Against the target we applied, not against the bar: the bar plays on from that target while the
        // engine renders the seek, so by the time the echo arrives it has already moved off it.
        var uiPosition = EngineToUiPosition(enginePosition);
        if (_awaitingSeekConfirmation && Math.Abs(uiPosition - _lastSeekUiPosition) < SeekEchoTolerance)
        {
            return;
        }

        ApplyLocalSeek(uiPosition);
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Track / engine feed
    // ─────────────────────────────────────────────────────────────────────────

    public void OnTrackChanged(TrackId trackId, TimeSpan realDuration)
    {
        // A new track invalidates any seek awaiting confirmation on the previous one.
        _awaitingSeekConfirmation = false;
        _currentTrackId = trackId;
        _currentTrackRealDuration = realDuration;
        _currentTrackDuration = ComputeUiDuration(realDuration);
        _anchorPosition = 0;
        _anchorTime = _utcNow();
        SmoothPosition = 0;
        _correction = 0f;
        UpdateTrackPlayedDuration(0, _currentTrackDuration);
    }

    public void OnTrackCleared()
    {
        _awaitingSeekConfirmation = false;
        _currentTrackId = default;
        _currentTrackRealDuration = TimeSpan.Zero;
        _currentTrackDuration = TimeSpan.Zero;
        _anchorPosition = 0;
        _anchorTime = _utcNow();
        SmoothPosition = 0;
        _correction = 0f;
        UpdateTrackPlayedDuration(0, TimeSpan.Zero);
        PositionChanged?.Invoke();
    }

    public void OnPositionReported(TrackId trackId, float enginePosition, TimeSpan realDuration)
    {
        if (trackId != _currentTrackId)
        {
            return;
        }

        // First position event from the new track — crossfade pipeline swap is done.
        IsCrossfadeInProgress = false;

        _currentTrackRealDuration = realDuration;
        var uiDuration = ComputeUiDuration(realDuration);
        _currentTrackDuration = uiDuration;

        var uiPosition = EngineToUiPosition(enginePosition);

        // Within the settle window, hold the bar rather than jump to a position that snaps away
        // from the just-requested target: backward (the engine's first post-seek position may be
        // slightly behind due to keyframe/snapshot snapping — MP3 keyframes, MOD pattern positions),
        // or a large forward jump (a stale pre-seek position that raced the engine's seek flag on a
        // quick reseek). A genuine slow-seek confirmation lands after the window, so it isn't caught.
        var postSeek = (_utcNow() - _lastSeekTime).TotalMilliseconds < 600;
        if (postSeek &&
            (uiPosition < _lastSeekUiPosition || uiPosition - _lastSeekUiPosition > SeekStaleForwardThreshold))
        {
            UpdateTrackPlayedDuration(SmoothPosition, uiDuration);
            return;
        }

        // A real position for the current track confirms any pending seek.
        _awaitingSeekConfirmation = false;

        // The confirmed position is rarely exactly where the bar is drawn — reports are throttled to a
        // few a second, and the engine holds them back entirely for half a second after a seek while the
        // pipeline flushes. Re-anchoring on the truth and leaving it there is what made a seek land as a
        // visible step. Anchor on the truth, but carry the difference as a correction that decays over
        // the next few frames, so the bar closes the gap by running a shade fast rather than jumping.
        var drift = SmoothPosition - uiPosition;
        _correction = Math.Abs(drift) <= MaxGlidedCorrection ? drift : 0f;
        _correctionTime = _utcNow();

        _anchorPosition = uiPosition;
        _anchorTime = _utcNow();

        UpdateTrackPlayedDuration(uiPosition, uiDuration);
    }

    // Only a real crossfade (fade > 0) needs the duration-smoothing workaround; an instant gapless
    // swap replaces the pipeline immediately, so position events are already correct.
    public void OnTransitionStarted(bool isCrossfade)
    {
        if (isCrossfade)
        {
            IsCrossfadeInProgress = true;
        }
    }

    public void OnCrossfadeSettingsChanged(bool enabled, int durationSeconds)
    {
        _crossfadeEnabled = enabled;
        _crossfadeDurationSeconds = durationSeconds;

        // Recalculate UI duration for the currently playing track.
        if (_currentTrackRealDuration > TimeSpan.Zero)
        {
            _currentTrackDuration = ComputeUiDuration(_currentTrackRealDuration);
        }
    }

    // Restart or freeze the anchor clock on a play-state change. The owning VM owns the 60fps timer,
    // so it starts/stops that separately; here we only reset the anchor so extrapolation continues
    // from the current visual position rather than jumping.
    public void OnPlayStateChanged(bool playing)
    {
        _anchorPosition = SmoothPosition;
        if (playing)
        {
            _anchorTime = _utcNow();
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Smooth tick
    // ─────────────────────────────────────────────────────────────────────────

    // Driven by the owning VM's 60fps timer. engineIsSeeking mirrors the play service's IsSeeking,
    // isPlaying its Playing state — both polled by the VM and passed in so the tracker stays free of
    // the service.
    public void Tick(bool isPlaying, bool engineIsSeeking)
    {
        // Track the engine's seeking state every tick so the transport animation follows it. Done
        // before the early-returns below because the bar is frozen (not advancing) during a seek.
        UpdateSeekingState(engineIsSeeking);

        if (_pauseSmoothUpdates)
        {
            return;
        }

        // Freeze only while the engine itself is rendering a seek (SID re-runs emulation up to the target):
        // it plays no audio and reports no position while it calculates, so anything extrapolated would
        // have to be taken back. A quick seek resumes playing immediately, so the bar plays on from the
        // target and the engine's confirmation lands within a frame or two of where it already is.
        if (IsSeeking)
        {
            return;
        }

        if (!isPlaying || _currentTrackDuration == TimeSpan.Zero)
        {
            return;
        }

        var elapsed = (_utcNow() - _anchorTime).TotalSeconds;
        var rate = 100.0 / _currentTrackDuration.TotalSeconds;
        SmoothPosition = Math.Clamp(_anchorPosition + (float)(elapsed * rate) + RemainingCorrection(), 0, 100);

        PositionChanged?.Invoke();

        // During crossfade, real position events carry the old track's ID and are filtered out, so
        // the time label won't update via OnPositionReported. Drive it from the smooth position for
        // those few seconds instead.
        if (IsCrossfadeInProgress)
        {
            UpdateTrackPlayedDuration(SmoothPosition, _currentTrackDuration);
        }
    }

    // What is left of the correction taken on at the last confirmed position, decaying linearly to zero
    // over CorrectionMs. At 60fps that is ~24 frames sharing a sub-pixel nudge each, which reads as the
    // bar simply carrying on.
    private float RemainingCorrection()
    {
        if (_correction == 0f)
        {
            return 0f;
        }

        var age = (_utcNow() - _correctionTime).TotalMilliseconds;
        if (age >= CorrectionMs)
        {
            _correction = 0f;
            return 0f;
        }

        return _correction * (float)(1.0 - age / CorrectionMs);
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Duration conversion (pure)
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    ///     Converts a UI-space position (0–100 over the UI duration) to an engine-space position
    ///     (0–100 over the real duration). Used when the user scrubs so the seek lands at the correct
    ///     real timestamp.
    /// </summary>
    public float ToEnginePosition(float uiPosition)
    {
        if (_currentTrackRealDuration <= TimeSpan.Zero || _currentTrackDuration <= TimeSpan.Zero)
        {
            return uiPosition;
        }

        if (_currentTrackDuration == _currentTrackRealDuration)
        {
            return uiPosition;
        }

        return (float)(uiPosition * _currentTrackDuration.TotalSeconds
                       / _currentTrackRealDuration.TotalSeconds);
    }

    // The visible playback duration for the UI. When crossfade is enabled this is realDuration minus the
    // crossfade window, so the progress bar reaches 100% exactly when the fade starts. Falls back to
    // realDuration when crossfade is disabled or would produce a non-positive UI duration.
    private TimeSpan ComputeUiDuration(TimeSpan realDuration)
    {
        // Only reserve the fade window on the bar when the engine will actually crossfade this track
        // (the same eligibility rule it uses). Shortening it for a track the engine advances gaplessly
        // instead would leave the bar stuck at 100% from the shortened end until the real end.
        if (!CrossfadeSettings.WillCrossfade(_crossfadeEnabled, _crossfadeDurationSeconds, realDuration))
        {
            return realDuration;
        }

        return realDuration - TimeSpan.FromSeconds(_crossfadeDurationSeconds);
    }

    // Converts an engine-space position (0–100 over the track's real duration) to UI space (0–100 over
    // the crossfade-shortened UI duration), clamped so the bar never travels into the crossfade window.
    private float EngineToUiPosition(float enginePosition)
    {
        var realTime = enginePosition / 100.0 * _currentTrackRealDuration.TotalSeconds;
        var uiTime = Math.Min(realTime, _currentTrackDuration.TotalSeconds);
        return _currentTrackDuration.TotalSeconds > 0
            ? (float)(uiTime / _currentTrackDuration.TotalSeconds * 100.0)
            : 0f;
    }

    private void UpdateSeekingState(bool engineIsSeeking)
    {
        if (engineIsSeeking == IsSeeking)
        {
            return;
        }

        IsSeeking = engineIsSeeking;
        if (engineIsSeeking)
        {
            _seekFreezeStart = _utcNow();
        }
        else
        {
            ReleaseSeekFreeze();
        }

        SeekingChanged?.Invoke();
    }

    // A slow seek freezes the bar for as long as the engine takes — a retro engine re-runs emulation up
    // to the target, which is seconds, not the frame or two a GStreamer seek costs. The anchor clock kept
    // running underneath that freeze: extrapolation is _anchorPosition + (now - _anchorTime) x rate, so
    // the frame the freeze lifted leapt the bar forward by the entire seek duration, and the engine's
    // first real position — which is the target, playback having restarted there — then dragged it
    // visibly back. Discount the frozen stretch from the anchor so the bar plays on from where it was held.
    private void ReleaseSeekFreeze()
    {
        if (_seekFreezeStart == DateTime.MinValue)
        {
            return;
        }

        // Only the frozen time this anchor actually spans: a seek re-requested (or a position confirmed)
        // mid-freeze re-anchors on its own target, and none of the freeze before that belongs to it.
        var frozenSince = _anchorTime > _seekFreezeStart ? _anchorTime : _seekFreezeStart;
        var frozen = _utcNow() - frozenSince;
        if (frozen > TimeSpan.Zero)
        {
            _anchorTime += frozen;
        }

        // Nothing left to glide in: the bar stood still while the engine worked, and a correction taken
        // on before the freeze is long stale by the time it lifts.
        _correction = 0f;
        _seekFreezeStart = DateTime.MinValue;
    }

    private void UpdateTrackPlayedDuration(float position, TimeSpan duration)
    {
        var elapsed = duration / 100 * Math.Max(0, position);

        // The labels are second-granularity, so only reformat and notify when the second actually turns.
        // This runs on every position update — once per frame during a crossfade — and previously
        // allocated two strings and raised two property notifications each time to produce identical text.
        var elapsedSeconds = (long)elapsed.TotalSeconds;
        var totalSeconds = (long)duration.TotalSeconds;
        if (elapsedSeconds == _lastElapsedSeconds && totalSeconds == _lastTotalSeconds)
        {
            return;
        }

        _lastElapsedSeconds = elapsedSeconds;
        _lastTotalSeconds = totalSeconds;

        ElapsedTime = elapsed.ToFormattedTime();
        TotalTime = duration.ToFormattedTime();
        TimeLabelsChanged?.Invoke();
    }
}