// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Windows.Input;
using Audora.Core;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Services;
using Audora.Extensions;
using ReactiveUI;

namespace Audora.ViewModels;

public class PlayerTransportViewModel : ReactiveObject
{
    private readonly IAlbumPlayService _albumPlayService;
    private readonly IMemoryMessageBus _messageBus;
    
    private AlbumTrackListView _currentView;
    
    private TrackPlayMode _trackPlayMode;
    public TrackPlayMode TrackPlayMode
    {
        get => _trackPlayMode;
        set
        {
            _trackPlayMode = value;
            this.RaisePropertyChanged();
        }
    }
    
    public string? AlbumTrackName { get; private set; }

    public string? TrackPlayedDuration { get; private set; }

    public ICommand PlayPauseCommand { get; }

    public ICommand SkipPreviousCommand { get; }

    public ICommand SkipNextCommand { get; }
    
    public ICommand BackToAlbumCommand { get; }

    public PlayerTransportViewModel(IMemoryMessageBus messageBus, IAlbumPlayService albumPlayService)
    {
        _albumPlayService = albumPlayService;

        _messageBus = messageBus;
        _messageBus.Subscribe<TrackPositionChangedEvent>(TrackPositionChanged);
        _messageBus.Subscribe<MediaPlayerStateChangedEvent>(MediaPlayerStateChanged);
        _messageBus.Subscribe<TrackChangedEvent>(TrackChanged);
        _messageBus.Subscribe<TrackPlaybackFinishedEvent>(TrackFinished);
        _messageBus.Subscribe<AlbumViewChangedEvent>(AlbumViewChanged);

        PlayPauseCommand = ReactiveCommand.Create(PlayPause);
        SkipPreviousCommand = ReactiveCommand.Create(SkipPrevious);
        SkipNextCommand = ReactiveCommand.Create(SkipNext);
        BackToAlbumCommand = ReactiveCommand.Create(BackToAlbum);
    }

    public PlayerState State => _albumPlayService.State;

    public float Position
    {
        get => _albumPlayService.Position;
        set => _albumPlayService.Position = value;
    }
    
    private void PlayPause()
    {
        switch (State)
        {
            case PlayerState.Stopped or PlayerState.Paused or PlayerState.Idle:
                _albumPlayService.Play();
                return;
            case PlayerState.Playing:
                _albumPlayService.Pause();
                break;
        }
    }

    private void SkipPrevious()
    {
        Position = 0;
        this.RaisePropertyChanged(nameof(Position));

        _albumPlayService.SkipPreviousTrack();
    }

    private void SkipNext()
    {
        Position = 0;
        this.RaisePropertyChanged(nameof(Position));

        _albumPlayService.SkipNextTrack();
    }

    private void ShuffleNext()
    {
        Position = 0;
        this.RaisePropertyChanged(nameof(Position));
        
        _albumPlayService.ShuffleNextTrack();
    }

    private void RepeatTrack()
    {
        Position = 0;
        this.RaisePropertyChanged(nameof(Position));
    }

    private void AlbumViewChanged(AlbumViewChangedEvent e)
    {
        _currentView = e.ViewType;
    }
    
    private void BackToAlbum()
    {
        if (_currentView == AlbumTrackListView.Albums)
        {
            _messageBus.Publish(new AlbumViewChangedEvent(AlbumTrackListView.Track));
        }
    }
    
    private void MediaPlayerStateChanged(MediaPlayerStateChangedEvent e)
    {
        this.RaisePropertyChanged(nameof(State));
    }

    private void TrackChanged(TrackChangedEvent e)
    {
        if (e.NewTrack is null)
        {
            return;
        }
        
        AlbumTrackName = $"{_albumPlayService.SelectedAlbum?.Name} - {e.NewTrack.Name}";
        this.RaisePropertyChanged(nameof(AlbumTrackName));

        _albumPlayService.Play();
        
        UpdateTrackPlayedDuration(0, e.NewTrack.Duration);
    }
    
    private void TrackPositionChanged(TrackPositionChangedEvent e)
    {
        this.RaisePropertyChanged(nameof(Position));

        UpdateTrackPlayedDuration(e.Position, e.Duration);
    }
    
    private void TrackFinished(TrackPlaybackFinishedEvent args)
    {
        switch (TrackPlayMode)
        {
            case TrackPlayMode.Normal:
                SkipNext();
                return;
            case TrackPlayMode.Shuffle:
                ShuffleNext();
                return;
            case TrackPlayMode.Repeat:
                RepeatTrack();
                return;
            default:
                throw new ArgumentOutOfRangeException();
        }
    }

    private void UpdateTrackPlayedDuration(float position, TimeSpan duration)
    {
        TrackPlayedDuration =
            $"{(duration / 100 * Math.Max(0, position)).ToMinutesSeconds()}/{duration.ToMinutesSeconds()}";
        
        this.RaisePropertyChanged(nameof(TrackPlayedDuration));
        this.RaisePropertyChanged(nameof(Position));
    }
}