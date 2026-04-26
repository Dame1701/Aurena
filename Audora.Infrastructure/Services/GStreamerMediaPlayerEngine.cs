// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core;
using Audora.Core.Configuration;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Core.Services;
using GLib;
using Gst;
using Microsoft.Extensions.Logging;
using Application = Gst.Application;
using DateTime = System.DateTime;
using Task = System.Threading.Tasks.Task;
using GstState = Gst.State;
using SeekType = Gst.SeekType;
using Thread = System.Threading.Thread;

namespace Audora.Infrastructure.Services;

internal sealed class GStreamerMediaPlayerEngine : IMediaPlayerEngine, IDisposable
{
    private const int PositionUpdateThrottleMs = 250;
    private const int SeekSettleMs = 500;

    private readonly CrossfadeSettings _crossfadeSettings;

    // All fields below are guarded by _lock unless noted otherwise
    private readonly Lock _lock = new();

    private readonly ILogger<GStreamerMediaPlayerEngine> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly Timer _positionTimer;

    private readonly GStreamerPipelineFactory _pipelineFactory;
    private readonly GStreamerSpectrumProcessor _spectrum;
    private readonly GStreamerEqualizerController _equalizer;
    private readonly GStreamerCrossfadeController _crossfade;

    // ── Pipeline state machine ───────────────────────────────────────────────
    //
    //  States (implicit — driven by _crossfade.IsActive + nullable pipeline refs):
    //
    //    Idle        _playbin=null,  crossfade.NextPlaybin=null,  crossfade.IsActive=false
    //                No media loaded. Initial state and state after a failed Load.
    //
    //    Ready       _playbin≠null,  crossfade.NextPlaybin=null,  crossfade.IsActive=false
    //                Pipeline built and paused. Transitions to Playing on Play().
    //
    //    Playing     _playbin≠null,  crossfade.NextPlaybin=null,  crossfade.IsActive=false
    //                Normal single-pipeline playback.
    //
    //    Preloaded   _playbin≠null,  crossfade.NextPlaybin≠null,  crossfade.IsActive=false
    //                Next track pre-rolled and waiting. CheckPosition() watches
    //                for the crossfade threshold.
    //
    //    Crossfading _playbin≠null,  crossfade.NextPlaybin≠null,  crossfade.IsActive=true
    //                FadeTimer is ticking, volumes ramping. Ends at
    //                CompleteCrossfade() when progress reaches 1.0 or EOS fires.
    //
    //  Transitions:
    //    Idle        → Ready        Load()
    //    Ready       → Playing      Play()
    //    Playing     → Paused       Pause()              (PlayerState changes; pipeline state stays)
    //    Playing     → Preloaded    PreloadNextTrack()
    //    Preloaded   → Crossfading  _crossfade.Begin()   (triggered by CheckPosition threshold)
    //    Crossfading → Playing      OnCrossfadeCompleted (fade done, old pipeline torn down)
    //    Any         → Idle         Load()               (cancels crossfade, rebuilds pipeline)
    //    Any         → Preloaded    _crossfade.Cancel() + PreloadNextTrack()
    //
    //  Invariant: crossfade.IsActive=true is only ever set inside GStreamerCrossfadeController.Begin(),
    //  which guards the transition with `if (_crossfadeActive || _nextPlaybin == null)`.
    //  Complete() and Cancel() both check `if (!_crossfadeActive)` before acting,
    //  making all three idempotent under concurrent calls.
    // ────────────────────────────────────────────────────────────────────────

    private Bus? _bus;
    private Element? _currentAudioFilter; // held to prevent GC of managed wrapper
    private Track? _currentTrack;
    private Element? _playbin;
    private double _userVolume = 1.0;
    private bool _isMuted;
    private bool _isDisposed;
    private DateTime _lastPositionUpdate = DateTime.MinValue; // timer-thread only
    private DateTime _lastSeekTime = DateTime.MinValue;
    private MainLoop? _glibLoop;

    public GStreamerMediaPlayerEngine(
        IMemoryMessageBus messageBus,
        CrossfadeSettings crossfadeSettings,
        ILogger<GStreamerMediaPlayerEngine> logger,
        GStreamerPipelineFactory pipelineFactory,
        GStreamerSpectrumProcessor spectrum,
        GStreamerEqualizerController equalizer)
    {
        _logger = logger;
        _messageBus = messageBus;
        _crossfadeSettings = crossfadeSettings;
        _pipelineFactory = pipelineFactory;
        _spectrum = spectrum;
        _equalizer = equalizer;
        _crossfade = new GStreamerCrossfadeController(
            crossfadeSettings,
            messageBus,
            GetSnapshot,
            new MessageHandler(OnBusMessage),
            new MessageHandler(OnNextBusMessage));
        _crossfade.Completed += OnCrossfadeCompleted;

        LogGStreamerPreflightDiagnostics();

        // NOTE: if the process exits after this line with no further log entry,
        // the GStreamer native libraries are present but crashing during init.
        // On Windows this is usually a broken installation or missing plugin registry.
        // Run `gst-inspect-1.0.exe` from a terminal to verify your GStreamer install.
        _logger.LogDebug("GStreamer: calling Application.Init()");
        Application.Init();
        _logger.LogDebug("GStreamer: Application.Init() complete");

        _glibLoop = new MainLoop();
        var glibThread = new Thread(() => _glibLoop.Run())
        {
            IsBackground = true,
            Name = "GStreamer GLib Loop"
        };
        glibThread.Start();

        messageBus.Subscribe<CrossfadeSettingsChangedEvent>(OnCrossfadeSettingsChanged).BindToApplicationLifetime();

        _positionTimer = new Timer(
            _ => CheckPosition(),
            null,
            TimeSpan.FromMilliseconds(100),
            TimeSpan.FromMilliseconds(100));
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Disposal
    // ─────────────────────────────────────────────────────────────────────────

    public void Dispose()
    {
        lock (_lock)
        {
            if (_isDisposed)
            {
                return;
            }

            _isDisposed = true;
            _currentAudioFilter = null;
        }

        _positionTimer.Dispose();
        _crossfade.Dispose(); // disposes fade timer + tears down next pipeline
        _equalizer.SetCurrent(null);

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

    // ─────────────────────────────────────────────────────────────────────────
    //  IMediaPlayerEngine
    // ─────────────────────────────────────────────────────────────────────────

    public PlayerState State { get; private set; } = PlayerState.NoMedia;

    public float Position
    {
        get
        {
            Element? playbin;
            Track? track;
            lock (_lock)
            {
                if (_isDisposed || State == PlayerState.NoMedia)
                {
                    return 0;
                }

                playbin = _playbin;
                track = _currentTrack;
            }

            if (playbin == null || track == null || track.Duration.TotalSeconds <= 0)
            {
                return 0;
            }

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
                if (_isDisposed)
                {
                    return;
                }

                playbin = _playbin;
                track = _currentTrack;
                _lastSeekTime = DateTime.UtcNow;
            }

            if (playbin == null || track == null)
            {
                return;
            }

            var nanoseconds = (long)(track.Duration.TotalSeconds * value / 100.0 * Constants.SECOND);
            playbin.Seek(
                1.0,
                Format.Time,
                SeekFlags.Flush | SeekFlags.Accurate,
                SeekType.Set, nanoseconds,
                SeekType.None, -1);
        }
    }

    public float Volume
    {
        get
        {
            lock (_lock)
            {
                return (float)_userVolume;
            }
        }
        set
        {
            Element? playbin;
            bool isMuted;
            lock (_lock)
            {
                _userVolume = Math.Clamp(value, 0f, 1f);
                playbin = _crossfade.IsActive ? null : _playbin;
                isMuted = _isMuted;
            }

            if (playbin != null && !isMuted)
            {
                try
                {
                    playbin["volume"] = _userVolume;
                }
                catch
                {
                    /* ignore */
                }
            }
        }
    }

    public bool IsMuted
    {
        get
        {
            lock (_lock)
            {
                return _isMuted;
            }
        }
        set
        {
            Element? playbin;
            lock (_lock)
            {
                _isMuted = value;
                playbin = _playbin;
            }

            if (playbin != null)
            {
                try
                {
                    playbin["mute"] = value;
                }
                catch
                {
                    /* ignore */
                }
            }

            if (!value)
            {
                lock (_lock)
                {
                    playbin = _playbin;
                }

                if (playbin != null)
                {
                    try
                    {
                        playbin["volume"] = _userVolume;
                    }
                    catch
                    {
                        /* ignore */
                    }
                }
            }
        }
    }

    public void Load(Track track)
    {
        // Cancel any in-progress crossfade / pre-load: we are starting fresh.
        _crossfade.Cancel();
        _crossfade.ClearNext();
        _equalizer.ClearNext();
        _spectrum.ClearNext();

        lock (_lock)
        {
            if (_isDisposed)
            {
                return;
            }

            _currentTrack = null;
        }

        DisconnectBus();

        Element? oldPlaybin;
        lock (_lock)
        {
            oldPlaybin = _playbin;
            _playbin = null;
            _currentAudioFilter = null;
        }

        _equalizer.SetCurrent(null);

        if (oldPlaybin != null)
        {
            oldPlaybin.SetState(GstState.Null);
            oldPlaybin.Dispose();
        }

        if (!File.Exists(track.FilePath))
        {
            lock (_lock)
            {
                _currentTrack = track;
            }

            UpdateState(PlayerState.NoMedia);
            _messageBus.Publish(new MediaEngineTrackLoadFailedEvent(
                track.Id,
                track.FilePath,
                "File not found"));
            return;
        }

        var (newPlaybin, newBus, audioFilter, equalizer) = _pipelineFactory.Build(track.FilePath);

        // Apply user volume and mute state — guards against any stale crossfade state.
        double userVolume;
        bool isMuted;
        lock (_lock)
        {
            userVolume = _userVolume;
            isMuted = _isMuted;
        }

        try
        {
            newPlaybin["volume"] = isMuted ? 0.0 : userVolume;
        }
        catch
        {
            /* ignore */
        }

        try
        {
            newPlaybin["mute"] = isMuted;
        }
        catch
        {
            /* ignore */
        }

        newBus.Message += OnBusMessage;

        lock (_lock)
        {
            _currentTrack = track;
            _playbin = newPlaybin;
            _bus = newBus;
            _lastSeekTime = DateTime.MinValue;
            _currentAudioFilter = audioFilter;
        }

        _equalizer.SetCurrent(equalizer);
        _equalizer.ApplyGains(equalizer);

        _pipelineFactory.AttachAudioFilter(newPlaybin, audioFilter);
        newPlaybin.SetState(GstState.Paused);
    }

    public void Play()
    {
        Element? playbin;
        lock (_lock)
        {
            if (_isDisposed)
            {
                return;
            }

            playbin = _playbin;
        }

        playbin?.SetState(GstState.Playing);
    }

    public void Pause()
    {
        Element? playbin;
        lock (_lock)
        {
            if (_isDisposed)
            {
                return;
            }

            playbin = _playbin;
        }

        playbin?.SetState(GstState.Paused);
    }

    public void Stop()
    {
        _crossfade.Cancel();
        _crossfade.ClearNext();
        _equalizer.ClearNext();
        _spectrum.ClearNext();
        DisconnectBus();

        Element? oldPlaybin;
        lock (_lock)
        {
            if (_isDisposed)
            {
                return;
            }

            oldPlaybin = _playbin;
            _playbin = null;
            _currentTrack = null;
            _currentAudioFilter = null;
        }

        _equalizer.SetCurrent(null);

        if (oldPlaybin != null)
        {
            Idle.Add(() =>
            {
                oldPlaybin.SetState(GstState.Null);
                oldPlaybin.Dispose();
                return false;
            });
        }

        UpdateState(PlayerState.NoMedia);
    }

    /// <summary>
    ///     Signals the engine that the crossfade has reached its natural end and
    ///     the next track should become current.
    /// </summary>
    public void CommitCrossfade()
    {
        _crossfade.ForceComplete();
    }

    public void PreloadNextTrack(Track? track)
    {
        _crossfade.Cancel();
        _crossfade.ClearNext();
        _equalizer.ClearNext();
        _spectrum.ClearNext();

        if (track == null)
        {
            return;
        }

        lock (_lock)
        {
            if (_isDisposed)
            {
                return;
            }
        }

        if (!File.Exists(track.FilePath))
        {
            return;
        }

        var (nextPlaybin, nextBus, audioFilter, equalizer) = _pipelineFactory.Build(track.FilePath);

        // Start silent — volume will ramp to 1 during crossfade.
        try
        {
            nextPlaybin["volume"] = 0.0;
        }
        catch
        {
            /* ignore */
        }

        nextBus.Message += OnNextBusMessage;

        _equalizer.SetNext(equalizer);
        _equalizer.ApplyGains(equalizer);
        _crossfade.SetNext(nextPlaybin, nextBus, track, equalizer, audioFilter);

        _pipelineFactory.AttachAudioFilter(nextPlaybin, audioFilter);

        // Pre-roll the next track into Paused so it is ready to play immediately.
        nextPlaybin.SetState(GstState.Paused);
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Bus management
    // ─────────────────────────────────────────────────────────────────────────

    private void DisconnectBus()
    {
        Bus? bus;
        lock (_lock)
        {
            bus = _bus;
            _bus = null;
        }

        if (bus == null)
        {
            return;
        }

        bus.Message -= OnBusMessage;
        bus.RemoveSignalWatch();
        // Defer native dispose to the GLib main loop so any callbacks already queued
        // for this bus complete before the underlying GObject ref is released.
        Idle.Add(() =>
        {
            bus.Dispose();
            return false;
        });
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Bus message handlers
    // ─────────────────────────────────────────────────────────────────────────

    private void OnBusMessage(object o, MessageArgs args)
    {
        var msg = args.Message;

        Element? currentPlaybin;
        lock (_lock)
        {
            currentPlaybin = _playbin;
        }

        switch (msg.Type)
        {
            case MessageType.Eos:
                HandleEndOfStream();
                break;

            case MessageType.Error:
                msg.ParseError(out var err, out var debug);
                _logger.LogError("[GStreamer] Pipeline error: {Error} | Debug: {Debug}", err?.Message, debug);
                UpdateState(PlayerState.NoMedia);
                break;

            case MessageType.StateChanged:
                if (msg.Src == currentPlaybin)
                {
                    msg.ParseStateChanged(out _, out var newState, out _);
                    if (newState != GstState.Ready)
                    {
                        HandleStateChange(newState);
                    }
                }

                break;

            case MessageType.Element:
                var elemStructure = msg.Structure;
                if (elemStructure?.Name == "spectrum")
                {
                    var structStr = elemStructure.ToString() ?? string.Empty;
                    if (structStr.Length > 0)
                    {
                        _spectrum.Process(structStr);
                    }
                }

                break;
        }
    }

    private void OnNextBusMessage(object o, MessageArgs args)
    {
        switch (args.Message.Type)
        {
            case MessageType.Eos:
                // The next track finished before crossfade triggered — snap to done.
                // Task.Run needed to escape the GLib bus callback thread before calling
                // ForceComplete (which disposes a Timer that may have an in-flight callback).
                _ = Task.Run(() =>
                {
                    try
                    {
                        _crossfade.ForceComplete();
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "[GStreamer] ForceComplete failed on next-pipeline EOS");
                    }
                });
                break;

            case MessageType.Error:
                args.Message.ParseError(out var err, out _);
                _logger.LogError("[GStreamer] Next pipeline error: {Error}", err?.Message);
                _crossfade.Cancel();
                _crossfade.ClearNext();
                _equalizer.ClearNext();
                _spectrum.ClearNext();
                break;

            case MessageType.Element:
                var elemStructure = args.Message.Structure;
                if (elemStructure?.Name == "spectrum")
                {
                    var structStr = elemStructure.ToString() ?? string.Empty;
                    if (structStr.Length > 0)
                    {
                        _spectrum.Process(structStr, true);
                    }
                }

                break;
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Crossfade completion
    // ─────────────────────────────────────────────────────────────────────────

    private void OnCrossfadeCompleted(CrossfadeTransition transition)
    {
        Element? oldPlaybin;
        Bus? oldBus;

        lock (_lock)
        {
            oldPlaybin = _playbin;
            oldBus = _bus;

            _playbin = transition.NextPlaybin;
            _bus = transition.NextBus;
            _currentTrack = transition.NextTrack;
            _currentAudioFilter = transition.NextAudioFilter;
        }

        _equalizer.PromoteNext();
        _spectrum.PromoteNext();

        // Restore user volume on the promoted pipeline.
        double userVol;
        bool muted;
        lock (_lock)
        {
            userVol = _userVolume;
            muted = _isMuted;
        }

        try { transition.NextPlaybin["volume"] = muted ? 0.0 : userVol; }
        catch { /* ignore */ }

        try { transition.NextPlaybin["mute"] = muted; }
        catch { /* ignore */ }

        // Tear down old pipeline outside the lock (GLib ops must not hold _lock).
        if (oldBus != null)
        {
            oldBus.Message -= OnBusMessage;
            oldBus.RemoveSignalWatch();
            Idle.Add(() =>
            {
                oldBus.Dispose();
                return false;
            });
        }

        if (oldPlaybin != null)
        {
            oldPlaybin.SetState(GstState.Null);
            oldPlaybin.Dispose();
        }

        _messageBus.Publish(new CrossfadeTrackAdvancedEvent());
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Playback state / EOS
    // ─────────────────────────────────────────────────────────────────────────

    private void HandleEndOfStream()
    {
        Track? track;
        lock (_lock)
        {
            track = _currentTrack;
        }

        if (_crossfade.IsActive)
        {
            // EOS arrived before the fade timer finished — complete immediately.
            _crossfade.ForceComplete();
            return;
        }

        if (track == null)
        {
            return;
        }

        _messageBus.Publish(new MediaEngineTrackPlaybackFinishedEvent(track.Id));
    }

    private void HandleStateChange(GstState newState)
    {
        var mapped = newState switch
        {
            GstState.Playing => PlayerState.Playing,
            GstState.Paused => PlayerState.Paused,
            _ => PlayerState.NoMedia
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
        {
            _messageBus.Publish(new MediaPlayerStateChangedEvent(newState));
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Position polling
    // ─────────────────────────────────────────────────────────────────────────

    private void CheckPosition()
    {
        Track? track;

        lock (_lock)
        {
            if (_isDisposed || _currentTrack == null || State != PlayerState.Playing)
            {
                return;
            }

            if ((DateTime.UtcNow - _lastSeekTime).TotalMilliseconds < SeekSettleMs)
            {
                return;
            }

            track = _currentTrack;
        }

        var pos = Position;

        var now = DateTime.UtcNow;
        if ((now - _lastPositionUpdate).TotalMilliseconds >= PositionUpdateThrottleMs)
        {
            _lastPositionUpdate = now;
            _messageBus.Publish(new MediaEngineTrackPositionChangedEvent(
                track.Id,
                pos,
                track.Duration));
        }

        // ── Crossfade trigger ────────────────────────────────────────────────
        if (_crossfadeSettings.Enabled
            && !_crossfade.IsActive
            && _crossfade.NextPlaybin != null
            && track.Duration.TotalSeconds > 0)
        {
            var remainingSeconds = track.Duration.TotalSeconds * (1.0 - pos / 100.0);
            var threshold = Math.Max(_crossfadeSettings.DurationSeconds, 1);

            if (remainingSeconds <= threshold)
            {
                _crossfade.Begin();
            }
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Engine snapshot (for crossfade controller callbacks)
    // ─────────────────────────────────────────────────────────────────────────

    private EngineSnapshot GetSnapshot()
    {
        lock (_lock)
        {
            return new EngineSnapshot(_playbin, _userVolume, _isMuted, _isDisposed);
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Settings
    // ─────────────────────────────────────────────────────────────────────────

    private void OnCrossfadeSettingsChanged(CrossfadeSettingsChangedEvent e)
    {
        _crossfadeSettings.Enabled = e.Enabled;
        _crossfadeSettings.DurationSeconds = e.DurationSeconds;

        if (!e.Enabled)
        {
            _crossfade.Cancel();
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  GStreamer preflight diagnostics
    // ─────────────────────────────────────────────────────────────────────────

    private void LogGStreamerPreflightDiagnostics()
    {
        _logger.LogDebug("GStreamer: preflight — OS: {OS}, 64-bit process: {Is64}",
            Environment.OSVersion, Environment.Is64BitProcess);

        if (OperatingSystem.IsWindows())
        {
            var envVars = new[]
            {
                "GSTREAMER_1_0_ROOT_MSVC_X86_64",
                "GSTREAMER_1_0_ROOT_MSVC_X86",
                "GSTREAMER_1_0_ROOT_X86_64",
                "GST_PLUGIN_PATH",
                "GST_PLUGIN_SYSTEM_PATH",
                "GST_REGISTRY_1_0"
            };

            var anyFound = false;
            foreach (var name in envVars)
            {
                var value = Environment.GetEnvironmentVariable(name);
                if (value is not null)
                {
                    _logger.LogDebug("GStreamer: {Var} = {Value}", name, value);
                    anyFound = true;
                }
            }

            if (!anyFound)
            {
                _logger.LogWarning(
                    "GStreamer: none of the expected GStreamer environment variables are set. " +
                    "GStreamer may not be installed — download the runtime MSI from gstreamer.freedesktop.org " +
                    "and ensure the install directory is on PATH.");
            }

            var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            var gstPathEntries = path
                .Split(Path.PathSeparator)
                .Where(p => p.Contains("gstreamer", StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (gstPathEntries.Count > 0)
            {
                foreach (var entry in gstPathEntries)
                {
                    _logger.LogDebug("GStreamer: PATH entry: {Entry}", entry);
                }
            }
            else
            {
                _logger.LogWarning("GStreamer: no GStreamer entries found in PATH");
            }
        }
    }
}
