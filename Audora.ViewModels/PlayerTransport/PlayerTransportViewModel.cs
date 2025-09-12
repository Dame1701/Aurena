// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Audora.Core;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.AudioEngine;
using Audora.Core.Extensions;
using Audora.Core.Models;
using ReactiveUI;

namespace Audora.ViewModels.PlayerTransport;

public class PlayerTransportViewModel : ReactiveObject
{
    private readonly IAudioPlayService _audioPlayService;
    private readonly IMemoryMessageBus _messageBus;
    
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
    }

    public PlayerState State => _audioPlayService.State;

    public float Position
    {
        get => _audioPlayService.Position;
        set => _audioPlayService.Position = value;
    }

    public bool ShowTrackPlayInfo => _audioPlayService.PlayingTrackCollection is not null;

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

        _audioPlayService.Play();
        
        UpdateTrackPlayedDuration(0, track.Duration);
    }
    
    private void TrackPositionChanged(MediaEngineTrackPositionChangedEvent e)
    {
        this.RaisePropertyChanged(nameof(Position));
        UpdateTrackPlayedDuration(e.Position, e.Duration);
    }

    private void UpdateTrackPlayedDuration(float position, TimeSpan duration)
    {
        TrackPlayedDuration =
            $"{(duration / 100 * Math.Max(0, position)).ToMinutesSeconds()}/{duration.ToMinutesSeconds()}";
        
        this.RaisePropertyChanged(nameof(TrackPlayedDuration));
        this.RaisePropertyChanged(nameof(Position));
    }
}