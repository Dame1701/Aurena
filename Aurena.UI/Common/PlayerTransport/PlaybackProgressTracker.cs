// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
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

    // A seek-requested echo within this many UI % of where we already hold the bar is our own local
    // scrub coming back round the bus; ApplyLocalSeek already applied it, so OnSeekRequestedElsewhere ignores it.
    private const float SeekEchoTolerance = 0.01f;

    private readonly Func<DateTime> _utcNow = utcNow ?? (() => DateTime.UtcNow);

    // Time-anchored extrapolation: position = _anchorPosition + (now - _anchorTime) * rate
    // This gives frame-rate independent, perfectly smooth playback progress with no lerp lag.
    private float _anchorPosition; // last confirmed position (0–100 in UI space)
    private DateTime _anchorTime; // when _anchorPosition was confirmed

    // True from a seek until the first engine position event confirms it. While set, the bar
    // holds at the seek target instead of extrapolating forward — engines that seek slowly
    // (e.g. SID, which re-runs emulation up to the target) emit no position events during the
    // calculation, so extrapolating would run the bar ahead and then snap it back on confirmation.
    private bool _awaitingSeekConfirmation;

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

    // Moves the bar (and time label) to a seek target in UI space and freezes it there until the engine
    // confirms the new position. The single place a seek is applied, whatever its source: the local
    // Position setter calls it directly, OnSeekRequestedElsewhere calls it for seeks made elsewhere. A
    // reseek simply re-enters with a new target and the engine cancels the in-flight calc.
    public void ApplyLocalSeek(float uiPosition)
    {
        _lastSeekUiPosition = uiPosition;
        _lastSeekTime = _utcNow();
        _anchorPosition = uiPosition;
        _anchorTime = _utcNow();
        SmoothPosition = uiPosition;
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
        var uiPosition = EngineToUiPosition(enginePosition);
        if (_awaitingSeekConfirmation && Math.Abs(uiPosition - SmoothPosition) < SeekEchoTolerance)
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

        // A real position for the current track confirms any pending seek; the bar may now
        // resume extrapolating from this anchor.
        _awaitingSeekConfirmation = false;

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

        // Freeze the bar while a seek is in flight rather than letting it drift on. _awaitingSeekConfirmation
        // covers a seek started via ApplyLocalSeek; IsSeeking (polled above) additionally covers one the
        // engine is rendering that never went through this VM — e.g. a seek requested from the Remote Web —
        // so the bar freezes and glows the same way instead of marching past the target.
        if (_awaitingSeekConfirmation || IsSeeking)
        {
            return;
        }

        if (!isPlaying || _currentTrackDuration == TimeSpan.Zero)
        {
            return;
        }

        var elapsed = (_utcNow() - _anchorTime).TotalSeconds;
        var rate = 100.0 / _currentTrackDuration.TotalSeconds;
        SmoothPosition = Math.Clamp(_anchorPosition + (float)(elapsed * rate), 0, 100);

        PositionChanged?.Invoke();

        // During crossfade, real position events carry the old track's ID and are filtered out, so
        // the time label won't update via OnPositionReported. Drive it from the smooth position for
        // those few seconds instead.
        if (IsCrossfadeInProgress)
        {
            UpdateTrackPlayedDuration(SmoothPosition, _currentTrackDuration);
        }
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
        SeekingChanged?.Invoke();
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