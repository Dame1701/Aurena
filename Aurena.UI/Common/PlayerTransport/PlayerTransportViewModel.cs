// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Windows.Input;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.Extensions;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.Shell;
using Aurena.Core.TypedIds;
using Aurena.UI.Icons;
using Avalonia.Threading;
using IconPacks.Avalonia.PhosphorIcons;
using ReactiveUI;
using ReactiveUI.Avalonia;

namespace Aurena.UI.Common;

public class PlayerTransportViewModel : ViewModelBase
{

    // A position report this far (in UI %) from the just-requested seek target, arriving inside the
    // settle window, is a stale pre-seek leak rather than a confirmation — hold rather than jump to it.
    private const float SeekStaleForwardThreshold = 5f;

    // A seek-requested echo within this many UI % of where we already hold the bar is our own local
    // scrub coming back round the bus; the setter already applied it, so SeekRequested ignores it.
    private const float SeekEchoTolerance = 0.01f;
    private readonly IAudioPlayService _audioPlayService;
    private readonly CompositeDisposable _busSubscriptions = new();
    private readonly IMemoryMessageBus _messageBus;

    // Time-anchored extrapolation: position = _anchorPosition + (now - _anchorTime) * rate
    // This gives frame-rate independent, perfectly smooth playback progress with no lerp lag.
    private float _anchorPosition; // last confirmed position (0–100 in UI space)
    private DateTime _anchorTime; // when _anchorPosition was confirmed

    // True from a seek until the first engine position event confirms it. While set, the bar
    // holds at the seek target instead of extrapolating forward — engines that seek slowly
    // (e.g. SID, which re-runs emulation up to the target) emit no position events during the
    // calculation, so extrapolating would run the bar ahead and then snap it back on confirmation.
    private bool _awaitingSeekConfirmation;
    private int _crossfadeDurationSeconds;

    // Crossfade settings — kept in sync via CrossfadeSettingsChangedEvent
    private bool _crossfadeEnabled;

    // True from the moment crossfade begins until the first position event from
    // the new track arrives. Used to drive the time label via smooth position
    // (real position events carry the old track's ID during this window) and to
    // suppress engine seeks that would land on the wrong pipeline.
    private bool _crossfadeInProgress;
    private TimeSpan _currentTrackDuration; // UI duration (= real − crossfade window)
    private TrackId _currentTrackId;
    private TimeSpan _currentTrackRealDuration; // actual track duration from the engine
    private IDisposable? _interpolationSubscription;

    // Mirrors the engine's IsSeeking, polled on the interpolation tick, to drive the "calculating"
    // animation on the transport. Only true for genuinely slow seeks, so instant seeks don't flash it.
    private DateTime _lastSeekTime = DateTime.MinValue;
    private float _lastSeekUiPosition;
    private bool _pauseSmoothUpdates;
    private ShellMode? _shellMode; // null = standard player shell
    private float _smoothPosition; // current displayed position (UI space)

    public PlayerTransportViewModel(
        IMemoryMessageBus messageBus,
        IAudioPlayService audioPlayService,
        IDispatcher dispatcher,
        CrossfadeSettings crossfadeSettings,
        VuMeterViewModel vuMeterViewModel,
        PlaybackWarningViewModel playbackWarningViewModel)
        : base(dispatcher)
    {
        _audioPlayService = audioPlayService;
        VuMeter = vuMeterViewModel;
        PlaybackWarning = playbackWarningViewModel;

        _crossfadeEnabled = crossfadeSettings.Enabled;
        _crossfadeDurationSeconds = crossfadeSettings.DurationSeconds;
        // Starts in the standard player shell (null); the host publishes ShellModeChangedEvent on every
        // change (including the initial active-plugin selection), so the shell syncs without any setting.

        _messageBus = messageBus;
        _busSubscriptions.Add(_messageBus.Subscribe<MediaEngineTrackPositionChangedEvent>(TrackPositionChanged));
        _busSubscriptions.Add(_messageBus.Subscribe<MediaEngineSeekRequestedEvent>(SeekRequested));
        _busSubscriptions.Add(_messageBus.Subscribe<MediaPlayerStateChangedEvent>(MediaPlayerStateChanged));
        _busSubscriptions.Add(_messageBus.Subscribe<TrackChangedEvent>(TrackChanged));
        _busSubscriptions.Add(_messageBus.Subscribe<TransitionStartedEvent>(OnTransitionStarted));
        _busSubscriptions.Add(_messageBus.Subscribe<CrossfadeSettingsChangedEvent>(OnCrossfadeSettingsChanged));
        _busSubscriptions.Add(_messageBus.Subscribe<VolumeChangedEvent>(OnVolumeChanged));
        _busSubscriptions.Add(_messageBus.Subscribe<ShellModeChangedEvent>(OnShellModeChanged));
        _busSubscriptions.Add(_messageBus.Subscribe<EqualizerGainsChangedEvent>(OnEqualizerGainsChanged));

        PlayPauseCommand = ReactiveCommand.Create(PlayPause);
        SkipPreviousCommand = ReactiveCommand.Create(SkipPrevious);
        SkipNextCommand = ReactiveCommand.Create(SkipNext);
        BackToAlbumCommand = ReactiveCommand.Create(BackToAlbum);
        MuteToggleCommand = ReactiveCommand.Create(MuteToggle);
        ToggleModeCommand = ReactiveCommand.Create<TrackPlayMode>(ToggleMode);
    }

    public VuMeterViewModel VuMeter { get; }

    /// <summary>The unsupported-track-type warning banner overlaid on the transport.</summary>
    public PlaybackWarningViewModel PlaybackWarning { get; }

    public TrackPlayMode TrackPlayMode
    {
        get => _audioPlayService.TrackPlayMode;
        set
        {
            _audioPlayService.TrackPlayMode = value;
            this.RaisePropertyChanged();
            // The mode decides whether previous is available (Shuffle greys it at the start of its history;
            // Normal/Repeat always allow it), so the button must refresh when the mode toggles.
            this.RaisePropertyChanged(nameof(IsSkipPreviousEnabled));
        }
    }

    public bool IsEnabled => _audioPlayService.State != PlayerState.NoMedia;

    /// <summary>True while the engine is running a slow seek calculation — drives the transport's seeking animation.</summary>
    public bool IsSeeking { get; private set; }

    // Null when idle so no tooltip shows on hover; set only while seeking so hovering the bar
    // explains why it's paused.
    public string? SeekTooltip => IsSeeking ? "Calculating seek position…" : null;

    public string? AlbumTrackName { get; private set; }

    /// <summary>The EQ curve currently applied, e.g. "Rock + Jazz" in auto-mode — blank when unset/off.</summary>
    public string? EqualizerLabel { get; private set; }

    // Default placeholders so both slots read "00:00" (subtle, disabled colour) before any media loads,
    // rather than sitting empty. Derived from the formatter so they track the same format the live values use.
    public string? ElapsedTime { get; private set; } = TimeSpan.Zero.ToFormattedTime();

    public string? TotalTime { get; private set; } = TimeSpan.Zero.ToFormattedTime();

    public ICommand PlayPauseCommand { get; }

    public ICommand SkipPreviousCommand { get; }

    public ICommand SkipNextCommand { get; }

    public ICommand BackToAlbumCommand { get; }

    public ICommand MuteToggleCommand { get; }

    // Clicking a mode toggle issues this command rather than two-way-binding the toggle's IsChecked.
    // The toggles display the active mode one-way, so at most one is ever checked — making "both on"
    // structurally impossible regardless of click order. Clicking the active mode again clears to Normal.
    public ICommand ToggleModeCommand { get; }

    public bool IsBackButtonVisible => _shellMode?.ShowBackButton ?? true;

    // A shell mode can disable Previous (e.g. a forward-only queue) and gate Next on its own condition
    // (e.g. whether a next queue item exists). The standard player shell (null) allows both. Both still
    // require media to be loaded (IsEnabled). Previous is additionally gated on the active play mode having
    // somewhere to go back to: shuffle greys it at the start of its heard history (see CanSkipPrevious).
    public bool IsSkipPreviousEnabled =>
        IsEnabled && (_shellMode?.AllowSkipPrevious ?? true) && _audioPlayService.CanSkipPrevious;

    public bool IsSkipNextEnabled => IsEnabled && (_shellMode?.AllowSkipNext ?? true);

    public PlayerState State => _audioPlayService.State;

    public float Volume
    {
        get => _audioPlayService.Volume * 100f;
        set
        {
            _audioPlayService.Volume = value / 100f;
            this.RaisePropertyChanged();
            this.RaisePropertyChanged(nameof(VolumeIcon));
            _messageBus.Publish(new VolumeChangedEvent(_audioPlayService.Volume, _audioPlayService.IsMuted));
        }
    }

    // Speaker glyph reflecting the current level: silent → none, up to half → low, above → high.
    // The muted state shows its own icon (see the view), so this only drives the un-muted button.
    public IconDescriptor VolumeIcon => Volume switch
    {
        <= 0f => PackIconPhosphorIconsKind.SpeakerNone,
        < 50f => PackIconPhosphorIconsKind.SpeakerLow,
        _ => PackIconPhosphorIconsKind.SpeakerHigh
    };

    public bool IsMuted
    {
        get => _audioPlayService.IsMuted;
        set
        {
            _audioPlayService.IsMuted = value;
            this.RaisePropertyChanged();
            this.RaisePropertyChanged(nameof(IsNotMuted));
            _messageBus.Publish(new VolumeChangedEvent(_audioPlayService.Volume, _audioPlayService.IsMuted));
        }
    }

    public bool IsNotMuted => !_audioPlayService.IsMuted;

    public float Position
    {
        get => _smoothPosition;
        set
        {
            // If a crossfade is in progress the new track's pipeline hasn't replaced the
            // old one yet, so seeking would land on the wrong track. Commit the crossfade
            // immediately first so the seek lands on the correct (incoming) pipeline.
            if (_crossfadeInProgress)
            {
                _audioPlayService.CommitCrossfade();
            }

            // Move and hold the bar at the target synchronously so the local scrub feels instant. The
            // service also echoes this as a MediaEngineSeekRequestedEvent, but SeekRequested skips our
            // own echo — its job is to do the same for seeks requested elsewhere (e.g. the Remote Web).
            _audioPlayService.Position = ToEnginePosition(value);
            ApplySeekTarget(value);
        }
    }

    public bool ShowTrackPlayInfo => _audioPlayService.PlayingTrackCollection is not null;

    public override void Dispose()
    {
        _busSubscriptions.Dispose();
        _interpolationSubscription?.Dispose();
        PlaybackWarning.Dispose();
        base.Dispose();
    }

    // Moves the bar (and time label) to a seek target in UI space and freezes it there until the engine
    // confirms the new position. The single place this VM reacts to a seek, whatever its source: the
    // local Position setter calls it directly, SeekRequested calls it for seeks made elsewhere. A reseek
    // simply re-enters with a new target and the engine cancels the in-flight calc.
    private void ApplySeekTarget(float uiPosition)
    {
        _lastSeekUiPosition = uiPosition;
        _lastSeekTime = DateTime.UtcNow;
        _anchorPosition = uiPosition;
        _anchorTime = DateTime.UtcNow;
        _smoothPosition = uiPosition;
        _awaitingSeekConfirmation = true;
        UpdateTrackPlayedDuration(uiPosition, _currentTrackDuration);
        this.RaisePropertyChanged(nameof(Position));
    }

    /// <summary>
    ///     Pause smooth position updates while user is dragging the slider.
    /// </summary>
    public void PauseSmoothUpdates(bool pause)
    {
        _pauseSmoothUpdates = pause;
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Crossfade helpers
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    ///     Returns the visible playback duration for the UI.
    ///     When crossfade is enabled this is <paramref name="realDuration" /> minus the
    ///     crossfade window, so the progress bar reaches 100% exactly when the fade starts.
    ///     Falls back to <paramref name="realDuration" /> when crossfade is disabled or
    ///     would produce a non-positive UI duration.
    /// </summary>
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

    /// <summary>
    ///     Converts a UI-space position (0–100 over <see cref="_currentTrackDuration" />)
    ///     to an engine-space position (0–100 over <see cref="_currentTrackRealDuration" />).
    ///     Used when the user scrubs so the seek lands at the correct real timestamp.
    /// </summary>
    private float ToEnginePosition(float uiPosition)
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

    // ─────────────────────────────────────────────────────────────────────────
    //  Commands
    // ─────────────────────────────────────────────────────────────────────────

    private void PlayPause()
    {
        switch (State)
        {
            case PlayerState.Paused:
                _audioPlayService.Play();
                return;
            case PlayerState.Playing:
                _audioPlayService.Pause();
                break;
            case PlayerState.NoMedia:
                break; // nothing loaded — no-op
        }
    }

    private void SkipPrevious()
    {
        _audioPlayService.SkipPreviousTrack();
    }

    private void SkipNext()
    {
        // A delegating shell mode (e.g. a jukebox queue) owns the advance — hand it off generically.
        // Otherwise Next is ordinary in-collection navigation.
        if (_shellMode is { DelegatesSkipNext: true } mode)
        {
            _messageBus.Publish(new ShellActionRequestedEvent(mode.Id, ShellAction.SkipNext));
            return;
        }

        _audioPlayService.SkipNextTrack();
    }

    private void MuteToggle()
    {
        IsMuted = !IsMuted;
    }

    // Toggling the active mode turns it off (back to Normal); toggling the other mode swaps to it.
    // Either way exactly one enum value is set, so the two toggles can never both read as checked.
    private void ToggleMode(TrackPlayMode mode)
    {
        TrackPlayMode = TrackPlayMode == mode ? TrackPlayMode.Normal : mode;
    }

    private void BackToAlbum()
    {
        var collection = _audioPlayService.PlayingTrackCollection;
        if (collection is null)
        {
            return;
        }

        var pluginName = collection.SourcePluginName;
        if (string.IsNullOrEmpty(pluginName))
        {
            return;
        }

        // Publish a single combined event so the host VM can switch the plugin tab,
        // load the collection, and set the Tracks view atomically — three separate
        // publishes would race because each one runs in its own Task.Run.
        _messageBus.Publish(new NavigateToPlayingCollectionEvent(pluginName, collection));
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Bus event handlers
    // ─────────────────────────────────────────────────────────────────────────

    private void MediaPlayerStateChanged(MediaPlayerStateChangedEvent e)
    {
        OnUi(() =>
        {
            if (e.State == PlayerState.Playing)
            {
                // Restart the anchor clock so extrapolation continues from the current
                // visual position rather than jumping.
                _anchorPosition = _smoothPosition;
                _anchorTime = DateTime.UtcNow;
                StartSmoothUpdates();
            }
            else
            {
                // Freeze: capture wherever the bar is right now so it stays put.
                _anchorPosition = _smoothPosition;
                StopSmoothUpdates();
            }

            this.RaisePropertyChanged(nameof(IsEnabled));
            this.RaisePropertyChanged(nameof(IsSkipPreviousEnabled));
            this.RaisePropertyChanged(nameof(IsSkipNextEnabled));
            this.RaisePropertyChanged(nameof(State));
        });
    }

    private void OnEqualizerGainsChanged(EqualizerGainsChangedEvent e)
    {
        OnUi(() =>
        {
            EqualizerLabel = ToTransportLabel(e.SourceLabel);
            this.RaisePropertyChanged(nameof(EqualizerLabel));
        });
    }

    // The gains event carries the source's own label: "Auto: …" from auto-mode, a preset name from the
    // dropdown, "Off" on bypass, or null for a hand-tweaked curve. Render a compact transport caption.
    private static string? ToTransportLabel(string? sourceLabel)
    {
        return sourceLabel switch
        {
            null => "EQ: Custom",
            "Off" => null, // bypassed — show nothing
            _ when sourceLabel.StartsWith("Auto:") => "EQ: " + sourceLabel["Auto:".Length..].Trim(),
            _ => "EQ: " + sourceLabel
        };
    }

    private void TrackChanged(TrackChangedEvent e)
    {
        OnUi(() =>
        {
            // A new track invalidates any seek awaiting confirmation on the previous one.
            _awaitingSeekConfirmation = false;

            // Advancing gives shuffle a track to go back to; reaching the start of its history takes it away —
            // so the previous button's availability can change on every track change.
            this.RaisePropertyChanged(nameof(IsSkipPreviousEnabled));

            var track = _audioPlayService.GetTrackFromIndex(e.TrackIndex);
            if (track is null)
            {
                _currentTrackId = default;
                _currentTrackRealDuration = TimeSpan.Zero;
                _currentTrackDuration = TimeSpan.Zero;
                _anchorPosition = 0;
                _anchorTime = DateTime.UtcNow;
                _smoothPosition = 0;
                AlbumTrackName = null;
                this.RaisePropertyChanged(nameof(Position));
                this.RaisePropertyChanged(nameof(AlbumTrackName));
                this.RaisePropertyChanged(nameof(ShowTrackPlayInfo));
                UpdateTrackPlayedDuration(0, TimeSpan.Zero);
                return;
            }

            _currentTrackId = track.Id;
            _currentTrackRealDuration = track.Duration;
            _currentTrackDuration = ComputeUiDuration(track.Duration);
            _anchorPosition = 0;
            _anchorTime = DateTime.UtcNow;
            _smoothPosition = 0;

            AlbumTrackName = $"{_audioPlayService.PlayingTrackCollection?.Name} - {track.Name}";
            this.RaisePropertyChanged(nameof(AlbumTrackName));
            this.RaisePropertyChanged(nameof(ShowTrackPlayInfo));

            _audioPlayService.Play();

            UpdateTrackPlayedDuration(0, _currentTrackDuration);
        });
    }

    private void TrackPositionChanged(MediaEngineTrackPositionChangedEvent e)
    {
        OnUi(() =>
        {
            if (e.TrackId != _currentTrackId)
            {
                return;
            }

            // First position event from the new track — crossfade pipeline swap is done.
            _crossfadeInProgress = false;

            _currentTrackRealDuration = e.Duration;
            var uiDuration = ComputeUiDuration(e.Duration);
            _currentTrackDuration = uiDuration;

            var uiPosition = EngineToUiPosition(e.Position);

            // Within the settle window, hold the bar rather than jump to a position that snaps away
            // from the just-requested target: backward (the engine's first post-seek position may be
            // slightly behind due to keyframe/snapshot snapping — MP3 keyframes, MOD pattern positions),
            // or a large forward jump (a stale pre-seek position that raced the engine's seek flag on a
            // quick reseek). A genuine slow-seek confirmation lands after the window, so it isn't caught.
            var postSeek = (DateTime.UtcNow - _lastSeekTime).TotalMilliseconds < 600;
            if (postSeek &&
                (uiPosition < _lastSeekUiPosition || uiPosition - _lastSeekUiPosition > SeekStaleForwardThreshold))
            {
                UpdateTrackPlayedDuration(_smoothPosition, uiDuration);
                return;
            }

            // A real position for the current track confirms any pending seek; the bar may now
            // resume extrapolating from this anchor.
            _awaitingSeekConfirmation = false;

            _anchorPosition = uiPosition;
            _anchorTime = DateTime.UtcNow;

            UpdateTrackPlayedDuration(uiPosition, uiDuration);
        });
    }

    // A seek was requested on the play service (carrying the engine-space target). Move the bar to it
    // exactly as a local scrub would — but skip our own echo: the Position setter already applied it
    // synchronously, so we only act here on a seek that originated elsewhere (e.g. the Remote Web),
    // where the bar is otherwise left sitting at the old position while the engine renders the seek.
    private void SeekRequested(MediaEngineSeekRequestedEvent e)
    {
        OnUi(() =>
        {
            var uiPosition = EngineToUiPosition(e.Position);
            if (_awaitingSeekConfirmation && Math.Abs(uiPosition - _smoothPosition) < SeekEchoTolerance)
            {
                return;
            }

            ApplySeekTarget(uiPosition);
        });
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

    private void OnTransitionStarted(TransitionStartedEvent e)
    {
        // Only a real crossfade (fade > 0) needs the duration-smoothing workaround; an instant
        // gapless swap replaces the pipeline immediately, so position events are already correct.
        if (e.FadeSeconds > 0)
        {
            OnUi(() => _crossfadeInProgress = true);
        }
    }

    private void OnCrossfadeSettingsChanged(CrossfadeSettingsChangedEvent e)
    {
        OnUi(() =>
        {
            _crossfadeEnabled = e.Enabled;
            _crossfadeDurationSeconds = e.DurationSeconds;

            // Recalculate UI duration for the currently playing track.
            if (_currentTrackRealDuration > TimeSpan.Zero)
            {
                _currentTrackDuration = ComputeUiDuration(_currentTrackRealDuration);
            }
        });
    }

    private void OnVolumeChanged(VolumeChangedEvent e)
    {
        OnUi(() =>
        {
            this.RaisePropertyChanged(nameof(Volume));
            this.RaisePropertyChanged(nameof(VolumeIcon));
            this.RaisePropertyChanged(nameof(IsMuted));
            this.RaisePropertyChanged(nameof(IsNotMuted));
        });
    }

    private void OnShellModeChanged(ShellModeChangedEvent e)
    {
        OnUi(() =>
        {
            _shellMode = e.Mode;
            this.RaisePropertyChanged(nameof(IsBackButtonVisible));
            this.RaisePropertyChanged(nameof(IsSkipPreviousEnabled));
            this.RaisePropertyChanged(nameof(IsSkipNextEnabled));
        });
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Smooth position / display
    // ─────────────────────────────────────────────────────────────────────────

    private void StartSmoothUpdates()
    {
        if (_interpolationSubscription != null)
        {
            return;
        }

        // 60fps timer drives smooth position interpolation while playing.
        _interpolationSubscription = Observable
            .Interval(TimeSpan.FromMilliseconds(16.67))
            .ObserveOn(AvaloniaScheduler.Instance)
            .Subscribe(_ => UpdateSmoothPosition());
    }

    private void StopSmoothUpdates()
    {
        _interpolationSubscription?.Dispose();
        _interpolationSubscription = null;
    }

    private void UpdateSeekingState()
    {
        var seeking = _audioPlayService.IsSeeking;
        if (seeking == IsSeeking)
        {
            return;
        }

        IsSeeking = seeking;
        this.RaisePropertyChanged(nameof(IsSeeking));
        this.RaisePropertyChanged(nameof(SeekTooltip));
    }

    private void UpdateTrackPlayedDuration(float position, TimeSpan duration)
    {
        ElapsedTime = (duration / 100 * Math.Max(0, position)).ToFormattedTime();
        TotalTime = duration.ToFormattedTime();

        this.RaisePropertyChanged(nameof(ElapsedTime));
        this.RaisePropertyChanged(nameof(TotalTime));
    }

    private void UpdateSmoothPosition()
    {
        // Poll the engine's seeking state every tick so the transport animation tracks it. Done
        // before the early-returns below because the bar is frozen (not advancing) during a seek.
        UpdateSeekingState();

        if (_pauseSmoothUpdates)
        {
            return;
        }

        // Freeze the bar while a seek is in flight rather than letting it drift on. _awaitingSeekConfirmation
        // covers a seek started here (the Position setter); IsSeeking (polled above) additionally covers one
        // the engine is rendering for that never went through this VM — e.g. a seek requested from the Remote
        // Web — so the bar freezes and glows the same way instead of marching past the target.
        if (_awaitingSeekConfirmation || IsSeeking)
        {
            return;
        }

        if (State != PlayerState.Playing || _currentTrackDuration == TimeSpan.Zero)
        {
            return;
        }

        var elapsed = (DateTime.UtcNow - _anchorTime).TotalSeconds;
        var rate = 100.0 / _currentTrackDuration.TotalSeconds;
        _smoothPosition = Math.Clamp(_anchorPosition + (float)(elapsed * rate), 0, 100);

        this.RaisePropertyChanged(nameof(Position));

        // During crossfade, real position events carry the old track's ID and are
        // filtered out, so the time label won't update via TrackPositionChanged.
        // Drive it from the smooth position for those few seconds instead.
        if (_crossfadeInProgress)
        {
            UpdateTrackPlayedDuration(_smoothPosition, _currentTrackDuration);
        }
    }
}