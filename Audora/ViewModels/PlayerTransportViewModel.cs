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

    public string? AlbumTrackName { get; private set; }

    public string? TrackPlayedDuration { get; private set; }

    public ICommand PlayPauseCommand { get; }

    public ICommand SkipPreviousCommand { get; }

    public ICommand SkipNextCommand { get; }

    public PlayerTransportViewModel(IMemoryMessageBus messageBus, IAlbumPlayService albumPlayService)
    {
        _albumPlayService = albumPlayService;

        messageBus.Subscribe<TrackPositionChangedEvent>(TrackPositionChanged);
        messageBus.Subscribe<MediaPlayerStateChangedEvent>(MediaPlayerStateChanged);
        messageBus.Subscribe<TrackChangedEvent>(TrackChanged);
        messageBus.Subscribe<TrackPlaybackFinishedEvent>(TrackFinished);

        PlayPauseCommand = ReactiveCommand.Create(Play);
        SkipPreviousCommand = ReactiveCommand.Create(SkipPrevious);
        SkipNextCommand = ReactiveCommand.Create(SkipNext);
    }

    public PlayerState State => _albumPlayService.State;

    public float Position
    {
        get => _albumPlayService.Position;
        set => _albumPlayService.Position = value;
    }
    
    private void Play()
    {
        if (State is PlayerState.Stopped or PlayerState.Paused or PlayerState.Idle)
        {
            _albumPlayService.Play();
        }

        if (State is PlayerState.Playing)
        {
            _albumPlayService.Pause();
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
        SkipNext();
    }

    private void UpdateTrackPlayedDuration(float position, TimeSpan duration)
    {
        TrackPlayedDuration =
            $"{(duration / 100 * Math.Max(0, position)).ToMinutesSeconds()}/{duration.ToMinutesSeconds()}";
        
        this.RaisePropertyChanged(nameof(TrackPlayedDuration));
        this.RaisePropertyChanged(nameof(Position));
    }
}