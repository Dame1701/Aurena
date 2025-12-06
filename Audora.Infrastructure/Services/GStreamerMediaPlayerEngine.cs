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
using Thread = System.Threading.Thread;

namespace Audora.Infrastructure.Services;

internal sealed class GStreamerMediaPlayerEngine : IMediaPlayerEngine, IDisposable
{
    private const int PositionUpdateThrottleMs = 250;

    private readonly IMemoryMessageBus _messageBus;
    private readonly Timer _positionTimer;
    private Track? _currentTrack;

    private MainLoop? _glibLoop;
    private bool _isDisposed;
    private DateTime _lastPositionUpdate = DateTime.MinValue;
    private float _lastValidPosition;

    private Element? _playbin;

    public GStreamerMediaPlayerEngine(IMemoryMessageBus messageBus)
    {
        _messageBus = messageBus;

        // Initialize GStreamer and GLib
        Application.Init();

        // Start GLib main loop on background thread
        _glibLoop = new MainLoop();
        var glibThread = new Thread(() => _glibLoop.Run())
        {
            IsBackground = true,
            Name = "GStreamer GLib Loop"
        };
        glibThread.Start();

        // Position polling timer (for UI updates)
        _positionTimer = new Timer(
            callback: _ => CheckPosition(),
            state: null,
            dueTime: TimeSpan.FromMilliseconds(100),
            period: TimeSpan.FromMilliseconds(100));
    }

    public void Dispose()
    {
        if (_isDisposed) return;
        _isDisposed = true;

        _positionTimer.Dispose();

        if (_playbin != null)
        {
            _playbin.SetState(GstState.Null);
            if (_playbin.Bus != null)
                _playbin.Bus.RemoveSignalWatch();
            _playbin.Dispose();
            _playbin = null;
        }

        if (_glibLoop != null)
        {
            _glibLoop.Quit();
            _glibLoop = null;
        }
    }

    public PlayerState State { get; private set; } = PlayerState.NoMedia;

    public float Position
    {
        get
        {
            if (_playbin == null || State == PlayerState.NoMedia) return 0;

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
            if (_playbin == null || _currentTrack == null) return;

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

    public void Load(Track track)
    {
        _currentTrack = track;
        _lastValidPosition = 0;

        if (!File.Exists(track.FilePath)) return;

        // Clean up old playbin
        if (_playbin != null)
        {
            _playbin.SetState(GstState.Null);
            if (_playbin.Bus != null)
                _playbin.Bus.RemoveSignalWatch();
            _playbin.Dispose();
            _playbin = null;
        }

        // Create fresh playbin
        _playbin = ElementFactory.Make("playbin", "playbin") ?? throw new Exception("Failed to create playbin");
        _playbin["uri"] = $"file://{Path.GetFullPath(track.FilePath)}";

        // Hook bus messages via AddWatch (GLib loop must be running)
        var bus = _playbin.Bus;
        bus.AddSignalWatch();
        bus.Message += OnBusMessage;

        // Pre-roll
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

    private void OnBusMessage(object o, MessageArgs args)
    {
        var msg = args.Message;

        switch (msg.Type)
        {
            case MessageType.Eos:
                HandleEndOfStream();
                break;

            case MessageType.Error:
                msg.ParseError(out var err, out var debug);
                Debug.WriteLine($"[GStreamer ERROR] {err.Message}");
                Debug.WriteLine($"[GStreamer DEBUG] {debug}");
                break;

            case MessageType.StateChanged:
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
        if (_currentTrack == null) return;

        // Dispatch to UI thread if necessary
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
        if (State == newState) return;

        State = newState;
        Task.Run(() => _messageBus.Publish(new MediaPlayerStateChangedEvent(State)));
    }

    private void CheckPosition()
    {
        if (_isDisposed || _currentTrack == null || State != PlayerState.Playing) return;

        var now = DateTime.UtcNow;
        if ((now - _lastPositionUpdate).TotalMilliseconds < PositionUpdateThrottleMs) return;

        _lastPositionUpdate = now;
        var pos = Position;

        // Ignore spurious jumps during seek
        if (pos > 1 && Math.Abs(pos - _lastValidPosition) > 50 && pos < _lastValidPosition) return;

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
