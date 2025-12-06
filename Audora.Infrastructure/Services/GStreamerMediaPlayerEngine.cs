// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Core.Services;
using GLib;
using Gst;
using Application = Gst.Application;
using DateTime = System.DateTime;
using Debug = System.Diagnostics.Debug;
using Task = System.Threading.Tasks.Task;
using GstState = Gst.State;
using SeekType = Gst.SeekType;

namespace Audora.Infrastructure.Services;

internal sealed class GStreamerMediaPlayerEngine : IMediaPlayerEngine, IDisposable
{
    private readonly IMemoryMessageBus _messageBus;
    private Pipeline? _pipeline;
    private Element? _playbin;
    private Track? _currentTrack;
    private PlayerState _currentState = PlayerState.NoMedia;
    private bool _isDisposed;
    private float _lastValidPosition;

    // Throttling for position updates
    private DateTime _lastPositionUpdate = DateTime.MinValue;
    private const int PositionUpdateThrottleMs = 250;

    // Position polling timer
    private readonly Timer _positionTimer;

    public GStreamerMediaPlayerEngine(IMemoryMessageBus messageBus)
    {
        _messageBus = messageBus;

        // Initialize GStreamer
        Application.Init();

        // Create position update timer (checks every 100ms, publishes if throttle allows)
        _positionTimer = new Timer(
            callback: _ => CheckPosition(),
            state: null,
            dueTime: TimeSpan.FromMilliseconds(100),
            period: TimeSpan.FromMilliseconds(100));
    }

    public void Dispose()
    {
        if (_isDisposed)
            return;

        _isDisposed = true;
        _positionTimer.Dispose();

        _pipeline?.SetState(GstState.Null);
        _pipeline?.Dispose();
        _playbin?.Dispose();
    }

    public PlayerState State => _currentState;

    public float Position
    {
        get
        {
            if (_pipeline == null || _currentState == PlayerState.NoMedia)
                return 0;

            if (_pipeline.QueryPosition(Format.Time, out var position))
            {
                if (_currentTrack is { Duration.TotalSeconds: > 0 })
                {
                    var positionSeconds = position / (double)Constants.SECOND;
                    return (float)(positionSeconds / _currentTrack.Duration.TotalSeconds * 100);
                }
            }

            return 0;
        }
        set
        {
            if (_pipeline == null || _currentTrack == null)
                return;

            var positionSeconds = _currentTrack.Duration.TotalSeconds * value / 100.0;
            var positionNanoseconds = (long)(positionSeconds * Constants.SECOND);

            var durationSeconds = _currentTrack.Duration.TotalSeconds;
            var durationNanoseconds = (long)(durationSeconds * Constants.SECOND);            
            
            // Store the target position to validate future updates
            _lastValidPosition = value;

            _pipeline.Seek(1.0, Format.Time, SeekFlags.Flush | SeekFlags.Accurate,
                SeekType.Set, positionNanoseconds,
                SeekType.Set, durationNanoseconds);
        }
    }

    public void Load(Track track)
    {
        _currentTrack = track;

        if (!File.Exists(track.FilePath))
        {
            return;
        }

        // Reset position tracking
        _lastValidPosition = 0;

        // Clean up existing pipeline
        if (_pipeline != null)
        {
            _pipeline.SetState(GstState.Null);
            _pipeline.Dispose();
        }

        // Create new pipeline with playbin
        _playbin = ElementFactory.Make("playbin", "playbin");
        if (_playbin == null)
        {
            throw new Exception("Failed to create GStreamer playbin element");
        }

        _playbin["uri"] = $"file://{Path.GetFullPath(track.FilePath)}";

        _pipeline = new Pipeline("audio-player");
        _pipeline.Add(_playbin);

        // Listen to bus messages
        var bus = _pipeline.Bus;
        bus.AddSignalWatch();
        bus.Message += OnBusMessage;

        // Set to paused state (ready to play)
        _pipeline.SetState(GstState.Paused);
        UpdateState(PlayerState.Paused);
    }

    public void Play()
    {
        if (_pipeline == null)
            return;

        _pipeline.SetState(GstState.Playing);
        UpdateState(PlayerState.Playing);
    }

    public void Pause()
    {
        if (_pipeline == null)
            return;

        _pipeline.SetState(GstState.Paused);
        UpdateState(PlayerState.Paused);
    }

    public void Stop()
    {
        if (_pipeline == null)
            return;

        _pipeline.SetState(GstState.Null);
        UpdateState(PlayerState.NoMedia);
    }

    private void OnBusMessage(object o, MessageArgs args)
    {
        var message = args.Message;

        switch (message.Type)
        {
            case MessageType.Eos: // End of stream
                HandleEndOfStream();
                break;

            case MessageType.Error:
                message.ParseError(out GException error, out string debug);
                Debug.WriteLine($"[GStreamer ERROR] {error.Message}");
                Debug.WriteLine($"[GStreamer DEBUG] {debug}");
                break;

            case MessageType.StateChanged:
                // Only care about pipeline state changes
                if (message.Src == _pipeline)
                {
                    message.ParseStateChanged(out _, out GstState newState, out _);
                    HandleStateChange(newState);
                }
                break;
        }
    }

    private void HandleEndOfStream()
    {
        if (_currentTrack == null)
            return;

        Task.Run(() =>
        {
            _messageBus.Publish(new MediaEngineTrackPlaybackFinishedEvent(_currentTrack.Id));
        });
    }

    private void HandleStateChange(GstState newState)
    {
        var previousState = _currentState;

        _currentState = newState switch
        {
            GstState.Playing => PlayerState.Playing,
            GstState.Paused => PlayerState.Paused,
            _ => PlayerState.NoMedia
        };

        // Only publish if state actually changed
        if (previousState != _currentState)
        {
            Task.Run(() =>
            {
                _messageBus.Publish(new MediaPlayerStateChangedEvent(_currentState));
            });
        }
    }

    private void UpdateState(PlayerState newState)
    {
        if (_currentState == newState)
            return;

        _currentState = newState;

        Task.Run(() =>
        {
            _messageBus.Publish(new MediaPlayerStateChangedEvent(_currentState));
        });
    }

    private void CheckPosition()
    {
        if (_isDisposed || _currentTrack == null || _currentState != PlayerState.Playing)
            return;

        // Throttle: only publish position updates every 250ms
        var now = DateTime.UtcNow;
        if ((now - _lastPositionUpdate).TotalMilliseconds < PositionUpdateThrottleMs)
        {
            return;
        }
        _lastPositionUpdate = now;

        var position = Position;

        // Skip publishing if position seems invalid (jumped backwards significantly during seek)
        if (position > 1 && Math.Abs(position - _lastValidPosition) > 50 && position < _lastValidPosition)
        {
            // Likely a spurious position during seek, skip this update
            return;
        }

        _lastValidPosition = position;

        Task.Run(() =>
        {
            _messageBus.Publish(new MediaEngineTrackPositionChangedEvent(
                _currentTrack.Id,
                position,
                _currentTrack.Duration));
        });
    }
}
