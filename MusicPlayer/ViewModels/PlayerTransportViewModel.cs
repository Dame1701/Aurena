// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Windows.Input;
using MusicPlayer.Core;
using MusicPlayer.Core.Events;
using MusicPlayer.Core.MessageBus;
using MusicPlayer.Core.Models;
using MusicPlayer.Core.Services;
using MusicPlayer.Extensions;
using MusicPlayer.Services;
using ReactiveUI;

namespace MusicPlayer.ViewModels;

public class PlayerTransportViewModel : ReactiveObject
{
    private readonly IAlbumPlayService _albumPlayService;
    private readonly IMediaPlayerEngine _playerEngine;

    public string? AlbumTrackName { get; private set; }

    public string? TrackPlayedDuration { get; private set; }

    public ICommand PlayPauseCommand { get; }

    public ICommand SkipPreviousCommand { get; }

    public ICommand SkipNextCommand { get; }

    public PlayerTransportViewModel(
        IMemoryMessageBus messageBus,
        IAlbumPlayService albumPlayService,
        IMediaPlayerEngine playerEngine)
    {
        _albumPlayService = albumPlayService;
        _playerEngine = playerEngine;

        messageBus.Subscribe<TrackPositionChangedEvent>(TrackPositionChanged);
        messageBus.Subscribe<MediaPlayerStateChangedEvent>(MediaPlayerStateChanged);
        messageBus.Subscribe<TrackPlaybackFinishedEvent>(TrackFinished);

        PlayPauseCommand = ReactiveCommand.Create(Play);
        SkipPreviousCommand = ReactiveCommand.Create(SkipPrevious);
        SkipNextCommand = ReactiveCommand.Create(SkipNext);
    }

    public PlayerState State => _playerEngine.State;

    public float Position
    {
        get => _playerEngine.Position;
        set => _playerEngine.Position = value;
    }

    public void LoadTrack(Track track)
    {
        _playerEngine.Load(track);

        AlbumTrackName = $"{_albumPlayService.SelectedAlbum?.Name} - {track.Name}";
        this.RaisePropertyChanged(nameof(AlbumTrackName));
        
        UpdateTrackPlayedDuration(0, track.Duration);
    }

    private void Play()
    {
        if (State is PlayerState.Stopped or PlayerState.Paused or PlayerState.Idle)
        {
            _playerEngine.Play();
        }

        if (State is PlayerState.Playing)
        {
            _playerEngine.Pause();
        }
    }

    private void SkipPrevious()
    {
        Position = 0;
        this.RaisePropertyChanged(nameof(Position));

        var track = _albumPlayService.GetPreviousTrack();
        _albumPlayService.SelectedTrack = track;

        if (track is not null)
        {
            LoadTrack(track.Track);
            Play();
        }
    }

    private void SkipNext()
    {
        Position = 0;
        this.RaisePropertyChanged(nameof(Position));

        var track = _albumPlayService.GetNextTrack();
        _albumPlayService.SelectedTrack = track;

        if (track is not null)
        {
            LoadTrack(track.Track);
            Play();
        }
    }

    private void TrackPositionChanged(TrackPositionChangedEvent e)
    {
        this.RaisePropertyChanged(nameof(Position));
        
        UpdateTrackPlayedDuration(e.Position, e.Duration);
    }

    private void MediaPlayerStateChanged(MediaPlayerStateChangedEvent e)
    {
        this.RaisePropertyChanged(nameof(State));
    }

    private void TrackFinished(TrackPlaybackFinishedEvent args)
    {
        SkipNext();
    }

    private void UpdateTrackPlayedDuration(float position, TimeSpan duration)
    {
        TrackPlayedDuration = $"{(duration / 100 * Math.Max(0, position)).ToMinutesSeconds()}/{duration.ToMinutesSeconds()}";
        this.RaisePropertyChanged(nameof(TrackPlayedDuration));
    }
}