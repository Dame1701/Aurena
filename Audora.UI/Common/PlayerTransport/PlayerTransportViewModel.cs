// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Windows.Input;
using Audora.Core;
using Audora.Core.Configuration;
using Audora.Core.Enums;
using Audora.Core.Events;
using Audora.Core.Extensions;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Core.TypedIds;
using Avalonia.Media;
using Avalonia.Threading;
using ReactiveUI;
using ReactiveUI.Avalonia;

namespace Audora.UI.Common;

public class PlayerTransportViewModel : ReactiveObject, IDisposable
{
    private readonly IAudioPlayService _audioPlayService;
    private readonly CompositeDisposable _busSubscriptions = new();
    private readonly IDispatcher _dispatcher;
    private readonly IJukeboxNowPlayingViewModel? _jukeboxNowPlayingViewModel;
    private readonly IMemoryMessageBus _messageBus;
    private AppMode _appMode;

    // Time-anchored extrapolation: position = _anchorPosition + (now - _anchorTime) * rate
    // This gives frame-rate independent, perfectly smooth playback progress with no lerp lag.
    private float _anchorPosition; // last confirmed position (0–100 in UI space)
    private DateTime _anchorTime; // when _anchorPosition was confirmed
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
    private bool _pauseSmoothUpdates;
    private float _smoothPosition; // current displayed position (UI space)

    public PlayerTransportViewModel(
        IMemoryMessageBus messageBus,
        IAudioPlayService audioPlayService,
        IDispatcher dispatcher,
        CrossfadeSettings crossfadeSettings,
        RemoteApiSettings remoteApiSettings,
        VuMeterViewModel vuMeterViewModel,
        IEnumerable<IJukeboxNowPlayingViewModel> jukeboxNowPlayingViewModels)
    {
        _audioPlayService = audioPlayService;
        _dispatcher = dispatcher;
        VuMeter = vuMeterViewModel;

        _crossfadeEnabled = crossfadeSettings.Enabled;
        _crossfadeDurationSeconds = crossfadeSettings.DurationSeconds;
        _appMode = remoteApiSettings.Mode;

        _jukeboxNowPlayingViewModel = jukeboxNowPlayingViewModels.FirstOrDefault();
        IsJukeboxModeAvailable = _jukeboxNowPlayingViewModel is not null;

        _messageBus = messageBus;
        _busSubscriptions.Add(_messageBus.Subscribe<MediaEngineTrackPositionChangedEvent>(TrackPositionChanged));
        _busSubscriptions.Add(_messageBus.Subscribe<MediaPlayerStateChangedEvent>(MediaPlayerStateChanged));
        _busSubscriptions.Add(_messageBus.Subscribe<TrackChangedEvent>(TrackChanged));
        _busSubscriptions.Add(_messageBus.Subscribe<CrossfadeStartedEvent>(OnCrossfadeStarted));
        _busSubscriptions.Add(_messageBus.Subscribe<CrossfadeSettingsChangedEvent>(OnCrossfadeSettingsChanged));
        _busSubscriptions.Add(_messageBus.Subscribe<VolumeChangedEvent>(OnVolumeChanged));
        _busSubscriptions.Add(_messageBus.Subscribe<AppModeChangedEvent>(OnAppModeChanged));

        PlayPauseCommand = ReactiveCommand.Create(PlayPause);
        SkipPreviousCommand = ReactiveCommand.Create(SkipPrevious);
        SkipNextCommand = ReactiveCommand.Create(SkipNext);
        BackToAlbumCommand = ReactiveCommand.Create(BackToAlbum);
        MuteToggleCommand = ReactiveCommand.Create(MuteToggle);
        SetPlayerModeCommand = ReactiveCommand.Create(() => SetMode(AppMode.Player));
        SetJukeboxModeCommand = ReactiveCommand.Create(() => SetMode(AppMode.Jukebox));
    }

    public VuMeterViewModel VuMeter { get; }

    public TrackPlayMode TrackPlayMode
    {
        get => _audioPlayService.TrackPlayMode;
        set
        {
            _audioPlayService.TrackPlayMode = value;
            this.RaisePropertyChanged();
        }
    }

    public bool IsEnabled => _audioPlayService.State != PlayerState.NoMedia;

    public string? AlbumTrackName { get; private set; }

    public string? TrackPlayedDuration { get; private set; }

    public ICommand PlayPauseCommand { get; }

    public ICommand SkipPreviousCommand { get; }

    public ICommand SkipNextCommand { get; }

    public ICommand BackToAlbumCommand { get; }

    public ICommand MuteToggleCommand { get; }

    public ICommand SetPlayerModeCommand { get; }

    public ICommand SetJukeboxModeCommand { get; }

    public bool IsJukeboxModeAvailable { get; }

    public Geometry? JukeboxModeIcon => _jukeboxNowPlayingViewModel?.JukeboxModeIcon;

    public bool IsPlayerMode => _appMode == AppMode.Player;

    public bool IsJukeboxMode => _appMode == AppMode.Jukebox;

    public bool IsBackButtonVisible => _appMode == AppMode.Player;

    public PlayerState State => _audioPlayService.State;

    public float Volume
    {
        get => _audioPlayService.Volume * 100f;
        set
        {
            _audioPlayService.Volume = value / 100f;
            this.RaisePropertyChanged();
            _messageBus.Publish(new VolumeChangedEvent(_audioPlayService.Volume, _audioPlayService.IsMuted));
        }
    }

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

            _audioPlayService.Position = ToEnginePosition(value);
            _anchorPosition = value;
            _anchorTime = DateTime.UtcNow;
            _smoothPosition = value;
            this.RaisePropertyChanged();
        }
    }

    public bool ShowTrackPlayInfo => _audioPlayService.PlayingTrackCollection is not null;

    public void Dispose()
    {
        _busSubscriptions.Dispose();
        _interpolationSubscription?.Dispose();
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
        if (!_crossfadeEnabled)
        {
            return realDuration;
        }

        var uiDuration = realDuration - TimeSpan.FromSeconds(_crossfadeDurationSeconds);
        return uiDuration > TimeSpan.Zero ? uiDuration : realDuration;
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
        _audioPlayService.SkipNextTrack();
    }

    private void MuteToggle()
    {
        IsMuted = !IsMuted;
    }

    private void SetMode(AppMode mode)
    {
        if (_appMode == mode)
        {
            return;
        }

        _appMode = mode;
        this.RaisePropertyChanged(nameof(IsPlayerMode));
        this.RaisePropertyChanged(nameof(IsJukeboxMode));
        this.RaisePropertyChanged(nameof(IsBackButtonVisible));
        _messageBus.Publish(new AppModeChangedEvent(mode));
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
        _dispatcher.Post(() =>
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
            this.RaisePropertyChanged(nameof(State));
        });
    }

    private void TrackChanged(TrackChangedEvent e)
    {
        _dispatcher.Post(() =>
        {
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
        _dispatcher.Post(() =>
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

            // Convert engine position (0-100 over realDuration) → UI position (0-100 over uiDuration).
            // Clamp so the bar never travels into the crossfade window.
            var realTime = e.Position / 100.0 * e.Duration.TotalSeconds;
            var uiTime = Math.Min(realTime, uiDuration.TotalSeconds);
            var uiPosition = uiDuration.TotalSeconds > 0
                ? (float)(uiTime / uiDuration.TotalSeconds * 100.0)
                : 0f;

            _anchorPosition = uiPosition;
            _anchorTime = DateTime.UtcNow;

            UpdateTrackPlayedDuration(uiPosition, uiDuration);
        });
    }

    private void OnCrossfadeStarted(CrossfadeStartedEvent e)
    {
        _dispatcher.Post(() => _crossfadeInProgress = true);
    }

    private void OnCrossfadeSettingsChanged(CrossfadeSettingsChangedEvent e)
    {
        _dispatcher.Post(() =>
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
        _dispatcher.Post(() =>
        {
            this.RaisePropertyChanged(nameof(Volume));
            this.RaisePropertyChanged(nameof(IsMuted));
            this.RaisePropertyChanged(nameof(IsNotMuted));
        });
    }

    private void OnAppModeChanged(AppModeChangedEvent e)
    {
        _dispatcher.Post(() =>
        {
            _appMode = e.Mode;
            this.RaisePropertyChanged(nameof(IsPlayerMode));
            this.RaisePropertyChanged(nameof(IsJukeboxMode));
            this.RaisePropertyChanged(nameof(IsBackButtonVisible));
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

    private void UpdateTrackPlayedDuration(float position, TimeSpan duration)
    {
        TrackPlayedDuration =
            $"{(duration / 100 * Math.Max(0, position)).ToFormattedTime()}/{duration.ToFormattedTime()}";

        this.RaisePropertyChanged(nameof(TrackPlayedDuration));
    }

    private void UpdateSmoothPosition()
    {
        if (_pauseSmoothUpdates)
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