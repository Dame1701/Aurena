// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Linq;
using System.Windows.Input;
using Audora.Core;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Extensions;
using Audora.Core.Models;
using Audora.Core.TypedIds;
using Avalonia.Threading;
using ReactiveUI;

namespace Audora.UI.Common;

public class PlayerTransportViewModel : ReactiveObject, IDisposable
{
    private readonly IAudioPlayService _audioPlayService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IDispatcher _dispatcher;
    private readonly IDisposable _interpolationSubscription;

    // Time-anchored extrapolation: position = _anchorPosition + (now - _anchorTime) * rate
    // This gives frame-rate independent, perfectly smooth playback progress with no lerp lag.
    private float _anchorPosition;          // last confirmed position (0–100)
    private DateTime _anchorTime;           // when _anchorPosition was confirmed
    private float _smoothPosition;          // current displayed position
    private TimeSpan _currentTrackDuration;
    private bool _pauseSmoothUpdates;
    private TrackId _currentTrackId;

    public PlayerTransportViewModel(IMemoryMessageBus messageBus, IAudioPlayService audioPlayService, IDispatcher dispatcher)
    {
        _audioPlayService = audioPlayService;
        _dispatcher = dispatcher;

        _messageBus = messageBus;
        _messageBus.Subscribe<MediaEngineTrackPositionChangedEvent>(TrackPositionChanged);
        _messageBus.Subscribe<MediaPlayerStateChangedEvent>(MediaPlayerStateChanged);
        _messageBus.Subscribe<TrackChangedEvent>(TrackChanged);

        PlayPauseCommand = ReactiveCommand.Create(PlayPause);
        SkipPreviousCommand = ReactiveCommand.Create(SkipPrevious);
        SkipNextCommand = ReactiveCommand.Create(SkipNext);
        BackToAlbumCommand = ReactiveCommand.Create(BackToAlbum);

        // 60fps timer drives smooth position updates
        _interpolationSubscription = Observable
            .Interval(TimeSpan.FromMilliseconds(16.67))
            .ObserveOn(RxApp.MainThreadScheduler)
            .Subscribe(_ => UpdateSmoothPosition());
    }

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

    public PlayerState State => _audioPlayService.State;

    public float Position
    {
        get => _smoothPosition;
        set
        {
            // User seek: snap the anchor to the new position immediately so extrapolation
            // runs forward from here, and the UI responds without waiting for the engine.
            _audioPlayService.Position = value;
            _anchorPosition = value;
            _anchorTime = DateTime.UtcNow;
            _smoothPosition = value;
            this.RaisePropertyChanged();
        }
    }

    public bool ShowTrackPlayInfo => _audioPlayService.PlayingTrackCollection is not null;

    /// <summary>
    /// Pause smooth position updates while user is dragging the slider.
    /// </summary>
    public void PauseSmoothUpdates(bool pause)
    {
        _pauseSmoothUpdates = pause;
    }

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
            default:
                throw new ArgumentOutOfRangeException();
        }
    }

    private void SkipPrevious() => _audioPlayService.SkipPreviousTrack();

    private void SkipNext() => _audioPlayService.SkipNextTrack();

    private void BackToAlbum()
    {
        _messageBus.Publish(new MediaBrowserTrackCollectionChangedEvent(_audioPlayService.PlayingTrackCollection));
        _messageBus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.Tracks));
    }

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
            }
            else
            {
                // Freeze: capture wherever the bar is right now so it stays put.
                _anchorPosition = _smoothPosition;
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
            if (track is null) return;

            _currentTrackId = track.Id;
            _anchorPosition = 0;
            _anchorTime = DateTime.UtcNow;
            _smoothPosition = 0;
            _currentTrackDuration = track.Duration;

            AlbumTrackName = $"{_audioPlayService.PlayingTrackCollection?.Name} - {track.Name}";
            this.RaisePropertyChanged(nameof(AlbumTrackName));
            this.RaisePropertyChanged(nameof(ShowTrackPlayInfo));

            _audioPlayService.Play();

            UpdateTrackPlayedDuration(0, track.Duration);
        });
    }

    private void TrackPositionChanged(MediaEngineTrackPositionChangedEvent e)
    {
        _dispatcher.Post(() =>
        {
            if (e.TrackId != _currentTrackId) return;

            // Recalibrate the anchor to the engine's confirmed position.
            // The next UpdateSmoothPosition call will extrapolate forward from here.
            _anchorPosition = e.Position;
            _anchorTime = DateTime.UtcNow;
            _currentTrackDuration = e.Duration;

            UpdateTrackPlayedDuration(e.Position, e.Duration);
        });
    }

    private void UpdateTrackPlayedDuration(float position, TimeSpan duration)
    {
        TrackPlayedDuration =
            $"{(duration / 100 * Math.Max(0, position)).ToMinutesSeconds()}/{duration.ToMinutesSeconds()}";

        this.RaisePropertyChanged(nameof(TrackPlayedDuration));
    }

    private void UpdateSmoothPosition()
    {
        if (_pauseSmoothUpdates) return;
        if (State != PlayerState.Playing || _currentTrackDuration == TimeSpan.Zero) return;

        var elapsed = (DateTime.UtcNow - _anchorTime).TotalSeconds;
        var rate = 100.0 / _currentTrackDuration.TotalSeconds;
        _smoothPosition = Math.Clamp(_anchorPosition + (float)(elapsed * rate), 0, 100);

        this.RaisePropertyChanged(nameof(Position));
    }

    public void Dispose()
    {
        _interpolationSubscription?.Dispose();
    }
}
