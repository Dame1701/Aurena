// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Core.Services;
using LibVLCSharp.Shared;
using Microsoft.Extensions.Logging;

namespace Audora.Infrastructure.Services;

internal sealed class VlcMediaPlayerEngine : IMediaPlayerEngine, IDisposable
{
    private const int PositionUpdateThrottleMs = 250;
    private readonly LibVLC _libVlc;
    private readonly ILogger<VlcMediaPlayerEngine> _logger;
    private readonly MediaPlayer _mediaPlayer;
    private readonly IMemoryMessageBus _messageBus;

    private Track? _currentTrack;
    private DateTime _lastPositionUpdate = DateTime.MinValue;
    private Media? _media;

    public VlcMediaPlayerEngine(IMemoryMessageBus messageBus, ILogger<VlcMediaPlayerEngine> logger)
    {
        _logger = logger;
        _messageBus = messageBus;

        LibVLCSharp.Shared.Core.Initialize();

        _libVlc = new LibVLC(false);
        if (_libVlc is null)
        {
            throw new InvalidOperationException("LibVLC failed to initialise — ensure libvlc is installed.");
        }

        _mediaPlayer = new MediaPlayer(_libVlc);
        _mediaPlayer.PositionChanged += RaisePositionChanged;
        _mediaPlayer.Playing += RaiseStateChanged;
        _mediaPlayer.Stopped += RaiseStateChanged;
        _mediaPlayer.Paused += RaiseStateChanged;
        _mediaPlayer.EndReached += EndReached;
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

    public PlayerState State
    {
        get
        {
            return _mediaPlayer.State switch
            {
                VLCState.Playing => PlayerState.Playing,
                VLCState.Paused => PlayerState.Paused,
                _ => PlayerState.NoMedia
            };
        }
    }

    public float Position
    {
        get => _mediaPlayer.Position * 100;
        set => _mediaPlayer.Position = value / 100;
    }

    public float Volume
    {
        get => _mediaPlayer.Volume / 100f;
        set => _mediaPlayer.Volume = (int)Math.Clamp(value * 100, 0, 100);
    }

    public bool IsMuted
    {
        get => _mediaPlayer.Mute;
        set => _mediaPlayer.Mute = value;
    }

    public void Load(Track track)
    {
        _currentTrack = track;
        if (!File.Exists(_currentTrack.FilePath))
        {
            _logger.LogWarning("Track file not found: '{Path}'", track.FilePath);
            _messageBus.Publish(new MediaEngineTrackLoadFailedEvent(
                track.Id,
                track.FilePath,
                "File not found"));
            return;
        }

        _logger.LogDebug("Loading track '{Name}' from '{Path}'", track.Name, track.FilePath);
        _media?.Dispose();
        _media = new Media(_libVlc, new Uri(_currentTrack.FilePath));
        _mediaPlayer.Media = _media;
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

    public void PreloadNextTrack(Track? track)
    {
        /* Crossfade not supported. */
    }

    public void CommitCrossfade()
    {
        /* Crossfade not supported. */
    }

    private void RaisePositionChanged(object? sender, MediaPlayerPositionChangedEventArgs args)
    {
        if (_currentTrack is null)
        {
            return;
        }

        // Throttle: only publish position updates every 250ms to avoid overwhelming the message bus
        var now = DateTime.UtcNow;
        if ((now - _lastPositionUpdate).TotalMilliseconds < PositionUpdateThrottleMs)
        {
            return;
        }

        _lastPositionUpdate = now;

        Task.Run(() =>
        {
            _messageBus.Publish(new MediaEngineTrackPositionChangedEvent(
                _currentTrack.Id,
                args.Position * 100,
                _currentTrack.Duration));
        });
    }

    private void RaiseStateChanged(object? sender, EventArgs value)
    {
        Task.Run(() => { _messageBus.Publish(new MediaPlayerStateChangedEvent(State)); });
    }

    private void EndReached(object? sender, EventArgs e)
    {
        if (_currentTrack is null)
        {
            return;
        }

        Task.Run(() => { _messageBus.Publish(new MediaEngineTrackPlaybackFinishedEvent(_currentTrack.Id)); });
    }
}