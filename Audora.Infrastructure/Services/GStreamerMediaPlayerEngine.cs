// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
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

    private Element? _playbin;
    private Track? _currentTrack;
    private bool _isDisposed;
    private float _lastValidPosition;

    // Position update throttling
    private DateTime _lastPositionUpdate = DateTime.MinValue;
    private const int PositionUpdateThrottleMs = 250;

    private readonly Timer _positionTimer;
    private readonly Timer _busTimer;

    public GStreamerMediaPlayerEngine(IMemoryMessageBus messageBus)
    {
        _messageBus = messageBus;

        Application.Init();

        // Poll GStreamer position
        _positionTimer = new Timer(
            callback: _ => CheckPosition(),
            state: null,
            dueTime: TimeSpan.FromMilliseconds(100),
            period: TimeSpan.FromMilliseconds(100));

        // Poll GStreamer bus for messages (signal watching requires GLib main loop)
        _busTimer = new Timer(
            callback: _ => PollBusMessages(),
            state: null,
            dueTime: TimeSpan.FromMilliseconds(50),
            period: TimeSpan.FromMilliseconds(50));
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        _positionTimer.Dispose();
        _busTimer.Dispose();

        if (_playbin != null)
        {
            _playbin.SetState(GstState.Null);
            _playbin.Dispose();
        }
    }

    public PlayerState State { get; private set; } = PlayerState.NoMedia;

    // ---------------------------
    // POSITION HANDLING
    // ---------------------------

    public float Position
    {
        get
        {
            if (_playbin == null || State == PlayerState.NoMedia)
            {
                return 0;
            }

            if (_playbin.QueryPosition(Format.Time, out var pos))
            {
                if (_currentTrack?.Duration.TotalSeconds > 0)
                {
                    var seconds = pos / (double)Constants.SECOND;
                    return (float)(seconds / _currentTrack.Duration.TotalSeconds * 100);
                }
            }

            return 0;
        }
        set
        {
            if (_playbin == null || _currentTrack == null)
            {
                return;
            }

            var seconds = _currentTrack.Duration.TotalSeconds * value / 100.0;
            var nanoseconds = (long)(seconds * Constants.SECOND);

            var totalNanoseconds = (long)(_currentTrack.Duration.TotalSeconds * Constants.SECOND);

            _lastValidPosition = value;

            _playbin.Seek(
                rate: 1.0,
                format: Format.Time,
                flags: SeekFlags.Flush | SeekFlags.Accurate,
                start_type: SeekType.Set, start: nanoseconds,
                stop_type: SeekType.Set, stop: totalNanoseconds);
        }
    }

    // ---------------------------
    // LOAD / PLAYBACK CONTROL
    // ---------------------------

    public void Load(Track track)
    {
        _currentTrack = track;
        _lastValidPosition = 0;

        if (!File.Exists(track.FilePath))
        {
            return;
        }

        // Cleanup old playbin
        if (_playbin != null)
        {
            _playbin.SetState(GstState.Null);
            _playbin.Dispose();
            _playbin = null;
        }

        // Create fresh playbin
        _playbin = ElementFactory.Make("playbin", "playbin");
        if (_playbin == null)
        {
            throw new Exception("Failed to create playbin");
        }

        _playbin["uri"] = $"file://{Path.GetFullPath(track.FilePath)}";

        // Pre-roll (bus will be polled by _busTimer)
        _playbin.SetState(GstState.Paused);
        UpdateState(PlayerState.Paused);
    }

    public void Play()
    {
        _playbin?.SetState(GstState.Playing);
        UpdateState(PlayerState.Playing);
    }

    public void Pause()
    {
        _playbin?.SetState(GstState.Paused);
        UpdateState(PlayerState.Paused);
    }

    public void Stop()
    {
        _playbin?.SetState(GstState.Null);
        UpdateState(PlayerState.NoMedia);
    }

    // ---------------------------
    // GStreamer BUS HANDLING
    // ---------------------------

    private void PollBusMessages()
    {
        if (_playbin == null || _isDisposed)
        {
            return;
        }

        var bus = _playbin.Bus;
        if (bus == null)
        {
            return;
        }

        // Poll all pending messages (non-blocking)
        while (bus.Pop() is { } msg)
        {
            ProcessMessage(msg);
            msg.Dispose();
        }
    }

    private void ProcessMessage(Message msg)
    {
        switch (msg)
        {
            case { Type: MessageType.Eos }:
                HandleEndOfStream();
                break;

            case { Type: MessageType.Error }:
                msg.ParseError(out GException err, out string debug);
                Debug.WriteLine($"[GStreamer ERROR] {err.Message}");
                Debug.WriteLine($"[GStreamer DEBUG] {debug}");
                break;

            case { Type: MessageType.StateChanged }:
                if (msg.Src == _playbin)
                {
                    msg.ParseStateChanged(out _, out var newState, out _);
                    HandleStateChange(newState);
                }
                break;
        }
    }

    private void HandleEndOfStream()
    {
        if (_currentTrack == null)
        {
            return;
        }

        Task.Run(() => _messageBus.Publish(new MediaEngineTrackPlaybackFinishedEvent(_currentTrack.Id)));
    }

    private void HandleStateChange(GstState newState)
    {
        var prev = State;

        State = newState switch
        {
            GstState.Playing => PlayerState.Playing,
            GstState.Paused => PlayerState.Paused,
            _ => PlayerState.NoMedia
        };

        if (prev != State)
        {
            Task.Run(() => _messageBus.Publish(new MediaPlayerStateChangedEvent(State)));
        }
    }

    private void UpdateState(PlayerState newState)
    {
        if (State == newState)
        {
            return;
        }

        State = newState;

        Task.Run(() => _messageBus.Publish(new MediaPlayerStateChangedEvent(State)));
    }

    // ---------------------------
    // POSITION UPDATES
    // ---------------------------

    private void CheckPosition()
    {
        if (_isDisposed || _currentTrack == null || State != PlayerState.Playing)
        {
            return;
        }

        var now = DateTime.UtcNow;
        if ((now - _lastPositionUpdate).TotalMilliseconds < PositionUpdateThrottleMs)
        {
            return;
        }

        _lastPositionUpdate = now;

        var pos = Position;

        // Ignore wild backward jumps during seek
        if (pos > 1 && Math.Abs(pos - _lastValidPosition) > 50 && pos < _lastValidPosition)
        {
            return;
        }

        _lastValidPosition = pos;

        Task.Run(() =>
        {
            _messageBus.Publish(new MediaEngineTrackPositionChangedEvent(
                _currentTrack.Id,
                pos,
                _currentTrack.Duration));
        });
    }
}