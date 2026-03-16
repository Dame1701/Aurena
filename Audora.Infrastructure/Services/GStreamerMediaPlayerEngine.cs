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

    // How long to suppress position events after a seek to let the pipeline flush
    private const int SeekSettleMs = 500;

    private readonly IMemoryMessageBus _messageBus;
    private readonly Timer _positionTimer;

    // All fields below are guarded by _lock unless stated otherwise
    private readonly Lock _lock = new();

    private Track? _currentTrack;
    private Element? _playbin;
    private Bus? _bus;
    private MainLoop? _glibLoop;

    private bool _isDisposed;
    private DateTime _lastPositionUpdate = DateTime.MinValue; // timer-thread only, no lock needed
    private DateTime _lastSeekTime = DateTime.MinValue;

    // Equalizer — gains persist across track changes, element recreated per pipeline
    private readonly double[] _equalizerGains = new double[10]; // guarded by _lock
    private Element? _currentEqualizer;                          // guarded by _lock

    public GStreamerMediaPlayerEngine(IMemoryMessageBus messageBus)
    {
        _messageBus = messageBus;

        Application.Init();

        // Start GLib main loop on a background thread so GStreamer bus signals are delivered
        _glibLoop = new MainLoop();
        var glibThread = new Thread(() => _glibLoop.Run())
        {
            IsBackground = true,
            Name = "GStreamer GLib Loop"
        };
        glibThread.Start();

        messageBus.Subscribe<EqualizerBandChangedEvent>(OnEqualizerBandChanged);

        // Poll position for UI updates
        _positionTimer = new Timer(
            callback: _ => CheckPosition(),
            state: null,
            dueTime: TimeSpan.FromMilliseconds(100),
            period: TimeSpan.FromMilliseconds(100));
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_isDisposed) return;
            _isDisposed = true;
            _currentEqualizer = null;
        }

        _positionTimer.Dispose();

        // Unsubscribe bus before disposing pipeline to prevent callbacks on disposed objects
        DisconnectBus();

        if (_playbin != null)
        {
            _playbin.SetState(GstState.Null);
            _playbin.Dispose();
            _playbin = null;
        }

        _glibLoop?.Quit();
        _glibLoop = null;
    }

    public PlayerState State { get; private set; } = PlayerState.NoMedia;

    public float Position
    {
        get
        {
            Element? playbin;
            Track? track;
            lock (_lock)
            {
                if (_isDisposed || State == PlayerState.NoMedia) return 0;
                playbin = _playbin;
                track = _currentTrack;
            }

            if (playbin == null || track == null || track.Duration.TotalSeconds <= 0) return 0;

            if (playbin.QueryPosition(Format.Time, out var pos))
            {
                var seconds = pos / (double)Constants.SECOND;
                return (float)(seconds / track.Duration.TotalSeconds * 100);
            }

            return 0;
        }
        set
        {
            Element? playbin;
            Track? track;
            lock (_lock)
            {
                if (_isDisposed) return;
                playbin = _playbin;
                track = _currentTrack;
                _lastSeekTime = DateTime.UtcNow;
            }

            if (playbin == null || track == null) return;

            var nanoseconds = (long)(track.Duration.TotalSeconds * value / 100.0 * Constants.SECOND);
            playbin.Seek(
                rate: 1.0,
                format: Format.Time,
                flags: SeekFlags.Flush | SeekFlags.Accurate,
                start_type: SeekType.Set, start: nanoseconds,
                stop_type: SeekType.None, stop: -1);
        }
    }

    public void Load(Track track)
    {
        lock (_lock)
        {
            if (_isDisposed) return;
            // Null out _currentTrack first so the timer callback bails safely during teardown
            _currentTrack = null;
        }

        // Disconnect old bus outside the lock (GLib operations must not run under _lock
        // to avoid potential deadlock with the GLib thread calling back into UpdateState)
        DisconnectBus();

        // Tear down the old pipeline outside the lock for the same reason
        Element? oldPlaybin;
        lock (_lock)
        {
            oldPlaybin = _playbin;
            _playbin = null;
            _currentEqualizer = null; // old equalizer is owned by oldPlaybin; don't touch after this
        }

        if (oldPlaybin != null)
        {
            oldPlaybin.SetState(GstState.Null);
            oldPlaybin.Dispose();
        }

        if (!File.Exists(track.FilePath))
        {
            lock (_lock) { _currentTrack = track; }
            UpdateState(PlayerState.NoMedia);
            return;
        }

        var newPlaybin = ElementFactory.Make("playbin", "playbin")
            ?? throw new Exception("Failed to create GStreamer playbin element");
        newPlaybin["uri"] = $"file://{Path.GetFullPath(track.FilePath)}";

        var newBus = newPlaybin.Bus ?? throw new Exception("Failed to get playbin bus");
        newBus.AddSignalWatch();
        newBus.Message += OnBusMessage;

        // Create a fresh equalizer element for this pipeline and apply the stored gains.
        // The element is created outside the lock because ElementFactory.Make is not
        // re-entrant with the GLib loop, but gains are read under the lock so any
        // concurrent OnEqualizerBandChanged call is fully serialised.
        var equalizer = ElementFactory.Make("equalizer-10bands", "equalizer");

        lock (_lock)
        {
            _currentTrack = track;
            _playbin = newPlaybin;
            _bus = newBus;
            _lastSeekTime = DateTime.MinValue;
            _currentEqualizer = equalizer;

            if (equalizer != null)
            {
                for (var i = 0; i < _equalizerGains.Length; i++)
                    equalizer[$"band{i}"] = _equalizerGains[i];
            }
        }

        if (equalizer != null)
        {
            try { newPlaybin["audio-filter"] = equalizer; }
            catch (Exception ex) { Debug.WriteLine($"[EQ] Failed to set audio-filter: {ex.Message}"); }
        }

        // Pre-roll: GStreamer will transition through Ready → Paused asynchronously;
        // state events come via the bus (see HandleStateChange, which filters Ready)
        newPlaybin.SetState(GstState.Paused);
    }

    public void Play()
    {
        lock (_lock) { if (_isDisposed) return; }
        _playbin?.SetState(GstState.Playing);
    }

    public void Pause()
    {
        lock (_lock) { if (_isDisposed) return; }
        _playbin?.SetState(GstState.Paused);
    }

    public void Stop()
    {
        lock (_lock) { if (_isDisposed) return; }
        _playbin?.SetState(GstState.Null);
    }

    /// <summary>
    /// Grabs the current bus reference under lock, clears the field, then unsubscribes
    /// and removes the signal watch outside the lock (GLib operations must not hold _lock).
    /// </summary>
    private void DisconnectBus()
    {
        Bus? bus;
        lock (_lock)
        {
            bus = _bus;
            _bus = null;
        }

        if (bus == null) return;
        bus.Message -= OnBusMessage;
        bus.RemoveSignalWatch();
    }

    private void OnBusMessage(object o, MessageArgs args)
    {
        var msg = args.Message;

        // Snapshot _playbin under lock to safely compare message source
        Element? currentPlaybin;
        lock (_lock) { currentPlaybin = _playbin; }

        switch (msg.Type)
        {
            case MessageType.Eos:
                HandleEndOfStream();
                break;

            case MessageType.Error:
                msg.ParseError(out var err, out var debug);
                Debug.WriteLine($"[GStreamer ERROR] {err.Message}");
                Debug.WriteLine($"[GStreamer DEBUG] {debug}");
                UpdateState(PlayerState.NoMedia);
                break;

            case MessageType.StateChanged:
                if (msg.Src == currentPlaybin)
                {
                    msg.ParseStateChanged(out _, out var newState, out _);
                    // Filter out the transient Ready state that occurs during pipeline
                    // setup/teardown to avoid spurious NoMedia events in the UI
                    if (newState != GstState.Ready)
                        HandleStateChange(newState);
                }
                break;
        }
    }

    private void OnEqualizerBandChanged(EqualizerBandChangedEvent e)
    {
        if (e.BandIndex < 0 || e.BandIndex >= _equalizerGains.Length) return;

        Element? eq;
        lock (_lock)
        {
            _equalizerGains[e.BandIndex] = e.Gain;
            eq = _currentEqualizer;
        }

        // Set the property on the live element outside the lock — GLib property access
        // is thread-safe and we must not hold _lock while calling into GStreamer.
        if (eq != null)
        {
            try { eq[$"band{e.BandIndex}"] = e.Gain; }
            catch (Exception ex) { Debug.WriteLine($"[EQ] Failed to set band {e.BandIndex}: {ex.Message}"); }
        }
    }

    private void HandleEndOfStream()
    {
        Track? track;
        lock (_lock) { track = _currentTrack; }
        if (track == null) return;

        Task.Run(() => _messageBus.Publish(new MediaEngineTrackPlaybackFinishedEvent(track.Id)));
    }

    private void HandleStateChange(GstState newState)
    {
        var mapped = newState switch
        {
            GstState.Playing => PlayerState.Playing,
            GstState.Paused  => PlayerState.Paused,
            _                => PlayerState.NoMedia
        };

        UpdateState(mapped);
    }

    private void UpdateState(PlayerState newState)
    {
        PlayerState prev;
        lock (_lock)
        {
            prev = State;
            State = newState;
        }

        if (prev != newState)
            Task.Run(() => _messageBus.Publish(new MediaPlayerStateChangedEvent(newState)));
    }

    private void CheckPosition()
    {
        Track? track;
        lock (_lock)
        {
            if (_isDisposed || _currentTrack == null || State != PlayerState.Playing) return;
            if ((DateTime.UtcNow - _lastSeekTime).TotalMilliseconds < SeekSettleMs) return;
            track = _currentTrack;
        }

        var now = DateTime.UtcNow;
        if ((now - _lastPositionUpdate).TotalMilliseconds < PositionUpdateThrottleMs) return;
        _lastPositionUpdate = now;

        var pos = Position;
        Task.Run(() =>
        {
            _messageBus.Publish(new MediaEngineTrackPositionChangedEvent(
                track.Id,
                pos,
                track.Duration));
        });
    }
}
