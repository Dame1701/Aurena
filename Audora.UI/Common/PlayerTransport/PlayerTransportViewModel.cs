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
using ReactiveUI;

namespace Audora.UI.Common;

public class PlayerTransportViewModel : ReactiveObject, IDisposable
{
    private readonly IAudioPlayService _audioPlayService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IDisposable _interpolationSubscription;

    // Smooth position interpolation
    private float _targetPosition;
    private float _smoothPosition;
    private DateTime _lastPositionUpdateTime;
    private TimeSpan _currentTrackDuration;
    private bool _isUserSeeking;
    private bool _pauseSmoothUpdates;

    public PlayerTransportViewModel(IMemoryMessageBus messageBus, IAudioPlayService audioPlayService)
    {
        _audioPlayService = audioPlayService;

        _messageBus = messageBus;
        _messageBus.Subscribe<MediaEngineTrackPositionChangedEvent>(TrackPositionChanged);
        _messageBus.Subscribe<MediaPlayerStateChangedEvent>(MediaPlayerStateChanged);
        _messageBus.Subscribe<TrackChangedEvent>(TrackChanged);

        PlayPauseCommand = ReactiveCommand.Create(PlayPause);
        SkipPreviousCommand = ReactiveCommand.Create(SkipPrevious);
        SkipNextCommand = ReactiveCommand.Create(SkipNext);
        BackToAlbumCommand = ReactiveCommand.Create(BackToAlbum);

        // Create smooth 60fps interpolation
        _interpolationSubscription = Observable
            .Interval(TimeSpan.FromMilliseconds(16.67)) // ~60fps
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
        get => _smoothPosition; // Return smooth interpolated position for UI
        set
        {
            // User is seeking
            _isUserSeeking = true;
            _audioPlayService.Position = value;

            // Snap smooth position to seek target immediately
            _smoothPosition = value;
            _targetPosition = value;
            this.RaisePropertyChanged();
        }
    }

    public bool ShowTrackPlayInfo => _audioPlayService.PlayingTrackCollection is not null;

    /// <summary>
    /// Pause smooth position updates while user is dragging the slider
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

    private void SkipPrevious()
    {
        _audioPlayService.SkipPreviousTrack();
    }

    private void SkipNext()
    {
        _audioPlayService.SkipNextTrack();
    }

    private void BackToAlbum()
    {
        _messageBus.Publish(new MediaBrowserTrackCollectionChangedEvent(_audioPlayService.PlayingTrackCollection));
        _messageBus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.Tracks));
    }

    private void MediaPlayerStateChanged(MediaPlayerStateChangedEvent e)
    {
        this.RaisePropertyChanged(nameof(IsEnabled));
        this.RaisePropertyChanged(nameof(State));
    }

    private void TrackChanged(TrackChangedEvent e)
    {
        var track = _audioPlayService.GetTrackFromIndex(e.TrackIndex);
        if (track is null)
        {
            return;
        }

        AlbumTrackName = $"{_audioPlayService.PlayingTrackCollection?.Name} - {track.Name}";
        this.RaisePropertyChanged(nameof(AlbumTrackName));
        this.RaisePropertyChanged(nameof(ShowTrackPlayInfo));

        // Reset smooth position for new track
        _smoothPosition = 0;
        _targetPosition = 0;
        _currentTrackDuration = track.Duration;
        _lastPositionUpdateTime = DateTime.UtcNow;

        _audioPlayService.Play();

        UpdateTrackPlayedDuration(0, track.Duration);
    }

    private void TrackPositionChanged(MediaEngineTrackPositionChangedEvent e)
    {
        // Detect large jumps (seeks from engine or user)
        var positionDifference = Math.Abs(e.Position - _targetPosition);
        var isSeek = positionDifference > 5.0f; // >5% difference = seek

        if (isSeek && !_isUserSeeking)
        {
            // Engine-initiated seek (e.g., track end), snap immediately
            _smoothPosition = e.Position;
            _targetPosition = e.Position;
            this.RaisePropertyChanged(nameof(Position));
        }
        else
        {
            // Normal playback update, set target for smooth interpolation
            _targetPosition = e.Position;
            _lastPositionUpdateTime = DateTime.UtcNow;
        }

        _isUserSeeking = false; // Clear seeking flag
        _currentTrackDuration = e.Duration;
        UpdateTrackPlayedDuration(e.Position, e.Duration);
    }

    private void UpdateTrackPlayedDuration(float position, TimeSpan duration)
    {
        TrackPlayedDuration =
            $"{(duration / 100 * Math.Max(0, position)).ToMinutesSeconds()}/{duration.ToMinutesSeconds()}";

        this.RaisePropertyChanged(nameof(TrackPlayedDuration));
    }

    private void UpdateSmoothPosition()
    {
        // Don't update position while user is dragging
        if (_pauseSmoothUpdates)
            return;

        if (State != PlayerState.Playing || _currentTrackDuration == TimeSpan.Zero)
        {
            // Not playing, just show target position
            if (Math.Abs(_smoothPosition - _targetPosition) > 0.01f)
            {
                _smoothPosition = _targetPosition;
                this.RaisePropertyChanged(nameof(Position));
            }
            return;
        }

        // Calculate predicted position based on elapsed time since last update
        var elapsed = (DateTime.UtcNow - _lastPositionUpdateTime).TotalSeconds;
        var progressPerSecond = 100.0f / (float)_currentTrackDuration.TotalSeconds;
        var predictedPosition = _targetPosition + (float)(elapsed * progressPerSecond);

        // Clamp to valid range
        predictedPosition = Math.Clamp(predictedPosition, 0, 100);

        // Smoothly interpolate current position towards predicted position
        // Using lerp with factor 0.2 gives nice smooth motion
        var difference = predictedPosition - _smoothPosition;
        _smoothPosition += difference * 0.2f;

        // Clamp smooth position to valid range
        _smoothPosition = Math.Clamp(_smoothPosition, 0, 100);

        // Update UI
        this.RaisePropertyChanged(nameof(Position));
    }

    public void Dispose()
    {
        _interpolationSubscription?.Dispose();
    }
}