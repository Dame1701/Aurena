// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using LibVLCSharp.Shared;
using MusicPlayer.Core;
using MusicPlayer.Core.Events;
using MusicPlayer.Core.MessageBus;
using MusicPlayer.Core.Models;
using MusicPlayer.Core.Services;

namespace MusicPlayer.Infrastructure.Services;

internal sealed class MediaPlayerEngine : IMediaPlayerEngine, IDisposable
{
    private readonly IMemoryMessageBus _messageBus;
    
    private readonly LibVLC _libVlc;
    private readonly MediaPlayer _mediaPlayer;
    private Media? _media;
    
    private Track? _currentTrack;

    public MediaPlayerEngine(IMemoryMessageBus messageBus)
    {
        _messageBus = messageBus;
        
        LibVLCSharp.Shared.Core.Initialize();
        
        _libVlc = new LibVLC(enableDebugLogs: false);
        if (_libVlc is null)
        {
            throw new Exception("[BUG] LibVLC is not initialized");
        }
        
        _mediaPlayer = new MediaPlayer(_libVlc);
        _mediaPlayer.PositionChanged += RaisePositionChanged;
        _mediaPlayer.Playing += RaiseStateChanged;
        _mediaPlayer.Stopped += RaiseStateChanged;
        _mediaPlayer.Paused += RaiseStateChanged;
        _mediaPlayer.EndReached += EndReached;
    }
    
    public PlayerState State
    {
        get
        {
            return _mediaPlayer.State switch
            {
                VLCState.Playing => PlayerState.Playing,
                VLCState.Paused => PlayerState.Paused,
                VLCState.Stopped => PlayerState.Stopped,
                _ => PlayerState.Idle
            };
        }
    }

    public float Position
    {
        get => _mediaPlayer.Position * 100;
        set => _mediaPlayer.Position = value / 100;
    }

    public void Load(Track track)
    {
        _currentTrack = track;
        if (!File.Exists(_currentTrack.FilePath))
        {
            return;
        }
        
        _media?.Dispose();
        _media = new Media(_libVlc, new Uri(_currentTrack.FilePath));
        _mediaPlayer.Media = _media;
    }

    private void RaisePositionChanged(object? sender, MediaPlayerPositionChangedEventArgs args)
    {
        if (_currentTrack is null)
        {
            return;
        }

        _messageBus.Publish(new TrackPositionChangedEvent(
            _currentTrack.Id, 
            args.Position * 100,
            _currentTrack.Duration));
    }

    private void RaiseStateChanged(object? sender, EventArgs value)
    {
        _messageBus.Publish(new MediaPlayerStateChangedEvent(State));
    }

    private void EndReached(object? sender, EventArgs e)
    {
        if (_currentTrack is null)
        {
            return;
        }

        Task.Run(() =>
        {
            _messageBus.Publish(new TrackPlaybackFinishedEvent(_currentTrack.Id));
        });
    }

    public void Play()
    {
        _mediaPlayer.Play();
    }

    public void Pause()
    {
        _mediaPlayer.Pause();
    }

    public void Stop()
    {
        if (_mediaPlayer.State != VLCState.Stopped)
        {
            _mediaPlayer.Stop();
        }
    }

    public void Dispose()
    {
        _mediaPlayer.PositionChanged -= RaisePositionChanged;
        _mediaPlayer.Playing -= RaiseStateChanged;
        _mediaPlayer.Stopped -= RaiseStateChanged;
        _mediaPlayer.Paused -= RaiseStateChanged;
        _mediaPlayer.EndReached -= EndReached;
        _mediaPlayer.Dispose();
        
        _media?.Dispose();
        _libVlc.Dispose();
    }
}