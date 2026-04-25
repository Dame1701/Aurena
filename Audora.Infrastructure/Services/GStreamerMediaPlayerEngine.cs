// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Globalization;
using System.Text.RegularExpressions;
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
using Uri = System.Uri;

namespace Audora.Infrastructure.Services;

internal sealed partial class GStreamerMediaPlayerEngine : IMediaPlayerEngine, IDisposable
{
    private const int PositionUpdateThrottleMs = 250;
    private const int SeekSettleMs = 500;
    private const int FadeIntervalMs = 50;
    private readonly CrossfadeSettings _crossfadeSettings;

    // ── Misc ─────────────────────────────────────────────────────────────────
    private readonly double[] _equalizerGains = new double[10]; // guarded by _lock

    // All fields below are guarded by _lock unless noted otherwise
    private readonly Lock _lock = new();

    private readonly ILogger<GStreamerMediaPlayerEngine> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly Timer _positionTimer;

    // ── Pipeline state machine ───────────────────────────────────────────────
    //
    //  States (implicit — driven by _crossfadeActive + nullable pipeline refs):
    //
    //    Idle        _playbin=null,  _nextPlaybin=null,  _crossfadeActive=false
    //                No media loaded. Initial state and state after a failed Load.
    //
    //    Ready       _playbin≠null,  _nextPlaybin=null,  _crossfadeActive=false
    //                Pipeline built and paused. Transitions to Playing on Play().
    //
    //    Playing     _playbin≠null,  _nextPlaybin=null,  _crossfadeActive=false
    //                Normal single-pipeline playback.
    //
    //    Preloaded   _playbin≠null,  _nextPlaybin≠null,  _crossfadeActive=false
    //                Next track pre-rolled and waiting. CheckPosition() watches
    //                for the crossfade threshold.
    //
    //    Crossfading _playbin≠null,  _nextPlaybin≠null,  _crossfadeActive=true
    //                FadeTimer is ticking, volumes ramping. Ends at
    //                CompleteCrossfade() when progress reaches 1.0 or EOS fires.
    //
    //  Transitions:
    //    Idle        → Ready        Load()
    //    Ready       → Playing      Play()
    //    Playing     → Paused       Pause()              (PlayerState changes; pipeline state stays)
    //    Playing     → Preloaded    PreloadNextTrack()
    //    Preloaded   → Crossfading  BeginCrossfade()     (triggered by CheckPosition threshold)
    //    Crossfading → Playing      CompleteCrossfade()  (fade done, old pipeline torn down)
    //    Any         → Idle         Load()               (cancels crossfade, rebuilds pipeline)
    //    Any         → Preloaded    CancelCrossfade() + PreloadNextTrack()
    //
    //  Invariant: _crossfadeActive=true is only ever set inside BeginCrossfade(),
    //  which guards the transition with `if (_crossfadeActive || _nextPlaybin == null)`.
    //  CompleteCrossfade() and CancelCrossfade() both check `if (!_crossfadeActive)`
    //  before acting, making all three idempotent under concurrent calls.
    // ────────────────────────────────────────────────────────────────────────

    private Bus? _bus;

    // ── Crossfade state ─────────────────────────────────────────────────────
    private bool _crossfadeActive;
    private DateTime _crossfadeStartTime;

    // ── Audio filter bins (equalizer + spectrum wrapped in a Bin) ────────────
    // _currentAudioFilter / _nextAudioFilter are set as playbin's "audio-filter".
    // They may be a Bin (eq+spectrum) or just the raw equalizer, guarded by _lock.
    private Element? _currentAudioFilter;
    private Element? _currentEqualizer;

    // ── Spectrum levels for VU meter blending during crossfade ───────────────
    private float[] _currentSpectrumLevels = new float[10];

    // ── Current track pipeline ──────────────────────────────────────────────
    private Track? _currentTrack;
    private Timer? _fadeTimer; // timer-thread only while active

    private MainLoop? _glibLoop;
    private bool _isDisposed;
    private bool _isMuted;
    private DateTime _lastPositionUpdate = DateTime.MinValue; // timer-thread only
    private DateTime _lastSeekTime = DateTime.MinValue;
    private Element? _nextAudioFilter;
    private Bus? _nextBus;
    private Element? _nextEqualizer;
    private Element? _nextPlaybin;
    private float[] _nextSpectrumLevels = new float[10];

    // ── Next track pipeline (crossfade pre-load) ────────────────────────────
    private Track? _nextTrack;
    private Element? _playbin;

    // ── Volume / mute — guarded by _lock ────────────────────────────────────
    private double _userVolume = 1.0;

    public GStreamerMediaPlayerEngine(
        IMemoryMessageBus messageBus,
        CrossfadeSettings crossfadeSettings,
        ILogger<GStreamerMediaPlayerEngine> logger)
    {
        _logger = logger;
        _messageBus = messageBus;
        _crossfadeSettings = crossfadeSettings;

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

        messageBus.Subscribe<EqualizerBandChangedEvent>(OnEqualizerBandChanged).BindToApplicationLifetime();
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
            _currentEqualizer = null;
            _nextEqualizer = null;
            _currentAudioFilter = null;
            _nextAudioFilter = null;
        }

        _positionTimer.Dispose();
        _fadeTimer?.Dispose();
        _fadeTimer = null;

        DisconnectBus();
        DisconnectNextBus();

        if (_playbin != null)
        {
            _playbin.SetState(GstState.Null);
            _playbin.Dispose();
            _playbin = null;
        }

        if (_nextPlaybin != null)
        {
            _nextPlaybin.SetState(GstState.Null);
            _nextPlaybin.Dispose();
            _nextPlaybin = null;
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
            Element? nextPlaybin;
            bool isMuted;
            lock (_lock)
            {
                _userVolume = Math.Clamp(value, 0f, 1f);
                playbin = _crossfadeActive ? null : _playbin;
                nextPlaybin = null;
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
        CancelCrossfade();
        ClearNextPipeline();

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
            _currentEqualizer = null;
            _currentAudioFilter = null;
        }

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

        var (newPlaybin, newBus, audioFilter, equalizer) = BuildPipeline(track.FilePath);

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
            _currentEqualizer = equalizer;
            _currentAudioFilter = audioFilter;

            ApplyEqualizerGains(equalizer);
        }

        AttachAudioFilter(newPlaybin, audioFilter);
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
        CancelCrossfade();
        ClearNextPipeline();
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
            _currentEqualizer = null;
            _currentAudioFilter = null;
        }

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
    ///     Pre-loads <paramref name="track" /> into a second pipeline so it is
    ///     instantly ready when the crossfade window opens.  Pass <c>null</c> to
    ///     discard any existing pre-load.
    /// </summary>
    public void CommitCrossfade()
    {
        CompleteCrossfade();
    }

    public void PreloadNextTrack(Track? track)
    {
        CancelCrossfade();
        ClearNextPipeline();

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

        var (nextPlaybin, nextBus, audioFilter, equalizer) = BuildPipeline(track.FilePath);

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

        lock (_lock)
        {
            _nextTrack = track;
            _nextPlaybin = nextPlaybin;
            _nextBus = nextBus;
            _nextEqualizer = equalizer;
            _nextAudioFilter = audioFilter;

            ApplyEqualizerGains(equalizer);
        }

        AttachAudioFilter(nextPlaybin, audioFilter);

        // Pre-roll the next track into Paused so it is ready to play immediately.
        nextPlaybin.SetState(GstState.Paused);
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Pipeline helpers
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    ///     Creates a playbin + bus, and builds the audio-filter chain.
    ///     Returns <c>audioFilter</c> — a Bin containing the equalizer and spectrum
    ///     element (or just the equalizer if spectrum is unavailable).
    ///     <c>equalizer</c> is the raw equalizer element for band-gain access.
    /// </summary>
    private (Element playbin, Bus bus, Element? audioFilter, Element? equalizer) BuildPipeline(string filePath)
    {
        var playbin = ElementFactory.Make("playbin", null)
                      ?? throw new Exception("Failed to create GStreamer playbin element");

        playbin["uri"] = new Uri(Path.GetFullPath(filePath)).AbsoluteUri;

        var bus = playbin.Bus ?? throw new Exception("Failed to get playbin bus");
        bus.AddSignalWatch();

        var equalizer = ElementFactory.Make("equalizer-10bands", null);
        var spectrum = TryBuildSpectrum();

        Element? audioFilter = null;

        if (equalizer != null && spectrum != null)
        {
            audioFilter = TryBuildAudioFilterBin(equalizer, spectrum)
                          ?? equalizer; // fall back to bare equalizer if bin fails
        }
        else
        {
            audioFilter = equalizer;
        }

        return (playbin, bus, audioFilter, equalizer);
    }

    private Element? TryBuildSpectrum()
    {
        try
        {
            var spectrum = ElementFactory.Make("spectrum", null);
            if (spectrum == null)
            {
                return null;
            }

            spectrum["bands"] = (uint)10;
            spectrum["threshold"] = -80;
            spectrum["post-messages"] = true;
            spectrum["interval"] = (ulong)16_000_000; // 16 ms → ~60 fps
            spectrum["message-magnitude"] = true;
            spectrum["message-phase"] = false;

            // Logarithmic frequency scale aligns bands with the EQ (GStreamer ≥ 1.14).
            try
            {
                spectrum["frequency-scale"] = (uint)1;
            }
            catch
            {
                /* older GStreamer — linear spacing is still useful */
            }

            return spectrum;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[Spectrum] gst-plugins-good spectrum element unavailable — VU meter disabled");
            return null;
        }
    }

    private Element? TryBuildAudioFilterBin(Element equalizer, Element spectrum)
    {
        try
        {
            var bin = new Bin("audio-processing");
            bin.Add(equalizer);
            bin.Add(spectrum);
            equalizer.Link(spectrum);

            var sinkPad = equalizer.GetStaticPad("sink");
            var srcPad = spectrum.GetStaticPad("src");
            if (sinkPad == null || srcPad == null)
            {
                return null;
            }

            bin.AddPad(new GhostPad("sink", sinkPad));
            bin.AddPad(new GhostPad("src", srcPad));

            return bin;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[Spectrum] Could not build audio-filter bin — falling back to equalizer only");
            return null;
        }
    }

    private void ApplyEqualizerGains(Element? equalizer)
    {
        // Must be called under _lock.
        if (equalizer == null)
        {
            return;
        }

        for (var i = 0; i < _equalizerGains.Length; i++)
        {
            equalizer[$"band{i}"] = _equalizerGains[i];
        }
    }

    private void AttachAudioFilter(Element playbin, Element? audioFilter)
    {
        if (audioFilter == null)
        {
            return;
        }

        try
        {
            playbin["audio-filter"] = audioFilter;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[Audio] Failed to set audio-filter");
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Spectrum parsing
    // ─────────────────────────────────────────────────────────────────────────

    private void ParseAndPublishSpectrum(string structStr, bool isNext = false)
    {
        try
        {
            // GStreamer structure string: magnitude=(float){ v0, v1, ..., v9 }
            var match = MagnitudeRegex().Match(structStr);
            if (!match.Success)
            {
                return;
            }

            var parts = match.Groups[1].Value
                .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

            var levels = new float[10];
            for (var i = 0; i < Math.Min(parts.Length, 10); i++)
            {
                if (float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var db))
                {
                    // Map dB (threshold=-80 to 0) → 0..1 normalised.
                    levels[i] = Math.Clamp((db + 80f) / 80f, 0f, 1f);
                }
            }

            // During crossfade both pipelines contribute to the output.
            // Merge per-band maximums so the VU meter reflects the full mixed signal.
            float[] merged;
            lock (_lock)
            {
                if (isNext)
                {
                    _nextSpectrumLevels = levels;
                }
                else
                {
                    _currentSpectrumLevels = levels;
                }

                merged = new float[10];
                for (var i = 0; i < 10; i++)
                {
                    merged[i] = Math.Max(_currentSpectrumLevels[i], _nextSpectrumLevels[i]);
                }
            }

            _messageBus.Publish(new SpectrumLevelChangedEvent(merged));
        }
        catch
        {
            /* ignore malformed messages */
        }
    }

    [GeneratedRegex(@"magnitude=\(float\)\{\s*([^}]+)\}")]
    private static partial Regex MagnitudeRegex();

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

    private void DisconnectNextBus()
    {
        Bus? bus;
        lock (_lock)
        {
            bus = _nextBus;
            _nextBus = null;
        }

        if (bus == null)
        {
            return;
        }

        bus.Message -= OnNextBusMessage;
        bus.RemoveSignalWatch();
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
                        ParseAndPublishSpectrum(structStr);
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
                // CompleteCrossfade (which disposes a Timer that may have an in-flight callback).
                _ = Task.Run(() =>
                {
                    try
                    {
                        CompleteCrossfade();
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "[GStreamer] CompleteCrossfade failed on next-pipeline EOS");
                    }
                });
                break;

            case MessageType.Error:
                args.Message.ParseError(out var err, out _);
                _logger.LogError("[GStreamer] Next pipeline error: {Error}", err?.Message);
                CancelCrossfade();
                ClearNextPipeline();
                break;

            case MessageType.Element:
                var elemStructure = args.Message.Structure;
                if (elemStructure?.Name == "spectrum")
                {
                    var structStr = elemStructure.ToString() ?? string.Empty;
                    if (structStr.Length > 0)
                    {
                        ParseAndPublishSpectrum(structStr, true);
                    }
                }

                break;
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Crossfade
    // ─────────────────────────────────────────────────────────────────────────

    private void BeginCrossfade()
    {
        lock (_lock)
        {
            if (_crossfadeActive || _nextPlaybin == null || _isDisposed)
            {
                return;
            }

            _crossfadeActive = true;
            _crossfadeStartTime = DateTime.UtcNow;
        }

        _nextPlaybin?.SetState(GstState.Playing);

        // Notify immediately so the UI can advance to the next track from 0:00,
        // allowing smooth extrapolation rather than a position jump at completion.
        _messageBus.Publish(new CrossfadeStartedEvent());

        // Create the timer before taking the lock so we don't hold the lock during
        // allocation.  If crossfade was cancelled in the window between the lock
        // release above and here, dispose the timer immediately.
        var timer = new Timer(
            _ => FadeTimerTick(),
            null,
            TimeSpan.Zero,
            TimeSpan.FromMilliseconds(FadeIntervalMs));

        lock (_lock)
        {
            if (_crossfadeActive)
            {
                _fadeTimer = timer;
            }
            else
            {
                timer.Dispose();
            }
        }
    }

    private void FadeTimerTick()
    {
        double elapsed, duration, userVolume;
        Element? playbin, nextPlaybin;

        lock (_lock)
        {
            if (!_crossfadeActive || _isDisposed)
            {
                return;
            }

            elapsed = (DateTime.UtcNow - _crossfadeStartTime).TotalSeconds;
            duration = Math.Max(_crossfadeSettings.DurationSeconds, 1);
            playbin = _playbin;
            nextPlaybin = _nextPlaybin;
            userVolume = _userVolume;
        }

        if (playbin == null || nextPlaybin == null)
        {
            CompleteCrossfade();
            return;
        }

        var progress = Math.Clamp(elapsed / duration, 0.0, 1.0);

        try
        {
            playbin["volume"] = userVolume * (1.0 - progress);
        }
        catch
        {
            /* ignore */
        }

        try
        {
            nextPlaybin["volume"] = userVolume * progress;
        }
        catch
        {
            /* ignore */
        }

        if (progress >= 1.0)
        {
            CompleteCrossfade();
        }
    }

    private void CompleteCrossfade()
    {
        Element? oldPlaybin;
        Bus? oldBus;
        Bus? newBus;
        Element? restoredPlaybin;

        Timer? timerToDispose;

        lock (_lock)
        {
            if (!_crossfadeActive)
            {
                return;
            }

            _crossfadeActive = false;

            // Take ownership of the fade timer under the lock so CancelCrossfade
            // cannot race with us on the same field.
            timerToDispose = _fadeTimer;
            _fadeTimer = null;

            oldPlaybin = _playbin;
            oldBus = _bus;
            newBus = _nextBus;

            _playbin = _nextPlaybin;
            _bus = _nextBus;
            _currentTrack = _nextTrack;
            _currentEqualizer = _nextEqualizer;
            _currentAudioFilter = _nextAudioFilter;

            _nextPlaybin = null;
            _nextBus = null;
            _nextTrack = null;
            _nextEqualizer = null;
            _nextAudioFilter = null;
            _currentSpectrumLevels = _nextSpectrumLevels; // promoted pipeline becomes current
            _nextSpectrumLevels = new float[10];

            // Capture the promoted pipeline inside the lock — reading _playbin after
            // releasing the lock would race with Dispose or a concurrent Load call.
            restoredPlaybin = _playbin;
        }

        // Dispose the fade timer outside the lock — Timer.Dispose waits for any
        // in-flight callback to finish, so holding _lock here would deadlock with
        // FadeTimerTick which also acquires _lock.
        timerToDispose?.Dispose();

        // Restore user volume on the new current pipeline.
        double userVol;
        bool muted;
        lock (_lock)
        {
            userVol = _userVolume;
            muted = _isMuted;
        }

        if (restoredPlaybin != null)
        {
            try
            {
                restoredPlaybin["volume"] = muted ? 0.0 : userVol;
            }
            catch
            {
                /* ignore */
            }

            try
            {
                restoredPlaybin["mute"] = muted;
            }
            catch
            {
                /* ignore */
            }
        }

        // Rewire bus: new current bus listens to OnBusMessage instead of OnNextBusMessage.
        if (newBus != null)
        {
            newBus.Message -= OnNextBusMessage;
            newBus.Message += OnBusMessage;
        }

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

    private void CancelCrossfade()
    {
        Timer? timerToDispose;
        Element? playbin;
        lock (_lock)
        {
            if (!_crossfadeActive)
            {
                return;
            }

            _crossfadeActive = false;
            timerToDispose = _fadeTimer;
            _fadeTimer = null;

            // Capture _playbin inside the lock — reading it after release races with
            // Dispose or Load which both modify _playbin under _lock.
            playbin = _playbin;
        }

        timerToDispose?.Dispose();

        // Restore current pipeline volume in case it was partially faded.
        double userVol2;
        bool muted2;
        lock (_lock)
        {
            userVol2 = _userVolume;
            muted2 = _isMuted;
        }

        if (playbin != null)
        {
            try
            {
                playbin["volume"] = muted2 ? 0.0 : userVol2;
            }
            catch
            {
                /* ignore */
            }

            try
            {
                playbin["mute"] = muted2;
            }
            catch
            {
                /* ignore */
            }
        }
    }

    private void ClearNextPipeline()
    {
        Element? nextPlaybin;
        Bus? nextBus;

        lock (_lock)
        {
            nextPlaybin = _nextPlaybin;
            nextBus = _nextBus;
            _nextPlaybin = null;
            _nextBus = null;
            _nextTrack = null;
            _nextEqualizer = null;
            _nextAudioFilter = null;
            _nextSpectrumLevels = new float[10];
        }

        if (nextBus != null)
        {
            nextBus.Message -= OnNextBusMessage;
            nextBus.RemoveSignalWatch();
            Idle.Add(() =>
            {
                nextBus.Dispose();
                return false;
            });
        }

        if (nextPlaybin != null)
        {
            nextPlaybin.SetState(GstState.Null);
            nextPlaybin.Dispose();
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Playback state / EOS
    // ─────────────────────────────────────────────────────────────────────────

    private void HandleEndOfStream()
    {
        bool crossfadeActive;
        Track? track;
        lock (_lock)
        {
            crossfadeActive = _crossfadeActive;
            track = _currentTrack;
        }

        if (crossfadeActive)
        {
            // EOS arrived before the fade timer finished — complete immediately.
            CompleteCrossfade();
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
        float pos;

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

        pos = Position;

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
        bool shouldTrigger;
        lock (_lock)
        {
            shouldTrigger = _crossfadeSettings.Enabled
                            && !_crossfadeActive
                            && _nextPlaybin != null
                            && track.Duration.TotalSeconds > 0;
        }

        if (shouldTrigger)
        {
            var remainingSeconds = track.Duration.TotalSeconds * (1.0 - pos / 100.0);
            var threshold = Math.Max(_crossfadeSettings.DurationSeconds, 1);

            if (remainingSeconds <= threshold)
            {
                BeginCrossfade();
            }
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Equalizer
    // ─────────────────────────────────────────────────────────────────────────

    private void LogGStreamerPreflightDiagnostics()
    {
        _logger.LogDebug("GStreamer: preflight — OS: {OS}, 64-bit process: {Is64}",
            Environment.OSVersion, Environment.Is64BitProcess);

        if (OperatingSystem.IsWindows())
        {
            // On Windows, GStreamer's official MSI sets these environment variables.
            // If none are present the installation is likely incomplete or not in PATH.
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

            // Log the PATH entries that mention 'gstreamer' so it's clear if the
            // GStreamer bin folder is present and which one is being used.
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

    private void OnEqualizerBandChanged(EqualizerBandChangedEvent e)
    {
        if (e.BandIndex < 0 || e.BandIndex >= _equalizerGains.Length)
        {
            return;
        }

        Element? eq, nextEq;
        lock (_lock)
        {
            _equalizerGains[e.BandIndex] = e.Gain;
            eq = _currentEqualizer;
            nextEq = _nextEqualizer;
        }

        SetEqualizerBand(eq, e.BandIndex, e.Gain);
        SetEqualizerBand(nextEq, e.BandIndex, e.Gain);
    }

    private void SetEqualizerBand(Element? eq, int bandIndex, double gain)
    {
        if (eq == null)
        {
            return;
        }

        try
        {
            eq[$"band{bandIndex}"] = gain;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[EQ] Failed to set band {BandIndex}", bandIndex);
        }
    }

    private void OnCrossfadeSettingsChanged(CrossfadeSettingsChangedEvent e)
    {
        _crossfadeSettings.Enabled = e.Enabled;
        _crossfadeSettings.DurationSeconds = e.DurationSeconds;

        if (!e.Enabled)
        {
            // If crossfade is turned off mid-fade, cancel gracefully.
            CancelCrossfade();
        }
    }
}