// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio.Events;
using Aurena.Audio.Pcm;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Services;
using Aurena.Core.TypedIds;
using Microsoft.Extensions.Logging;

namespace Aurena.Audio.Engines;

internal sealed class RoutingMediaPlayerEngine : IMediaPlayerEngine, IDisposable
{
    private const int SeekSettleMs = 500;

    private readonly IPcmBridge _bridge;
    private readonly CrossfadeSettings _crossfadeSettings;
    private readonly Dictionary<string, Func<IMediaPlayerEngine>> _engineFactories;
    private readonly Lock _lock = new();
    private readonly ILogger<RoutingMediaPlayerEngine> _logger;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly CrossfadeOrchestrator _orchestrator;
    private readonly Timer _positionTimer;
    private readonly Func<DateTime> _utcNow;

    private IMediaPlayerEngine? _activeEngine;
    private ITrack? _activeTrack;
    private bool _isDisposed;
    private bool _isMuted;
    private DateTime _lastSeekUtc = DateTime.MinValue;
    private ITrack? _pendingNextTrack;
    private float _userVolume;

    public RoutingMediaPlayerEngine(
        IEnumerable<IEngineContributor> contributors,
        CrossfadeOrchestrator orchestrator,
        CrossfadeSettings crossfadeSettings,
        VolumeSettings volumeSettings,
        IMemoryMessageBus messageBus,
        IPcmBridge bridge,
        IMediaPoolService mediaPoolService,
        ILogger<RoutingMediaPlayerEngine> logger,
        Func<DateTime>? utcNow = null)
    {
        _orchestrator = orchestrator;
        _crossfadeSettings = crossfadeSettings;
        _messageBus = messageBus;
        _bridge = bridge;
        _mediaPoolService = mediaPoolService;
        _logger = logger;
        _utcNow = utcNow ?? (() => DateTime.UtcNow);

        // Restore the persisted user level/mute so the app comes up at the volume it was left at.
        _userVolume = Math.Clamp(volumeSettings.Level, 0f, 1f);
        _isMuted = volumeSettings.IsMuted;
        _bridge.Volume = EffectiveVolumeLocked();

        // A grouped add, not ToDictionary: two contributors claiming one extension would make ToDictionary
        // throw an unhandled ArgumentException during DI construction, so the app would fail to start with
        // nothing in the UI to say why. Nothing collides today, but `.dsf` is one plugin away from it — it
        // is both DSD Stream File and Dreamcast Sound Format. First claim wins and the loser is logged, so
        // a collision costs one format its engine instead of costing the user the whole app.
        _engineFactories = new Dictionary<string, Func<IMediaPlayerEngine>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (extension, contributor) in contributors.SelectMany(c => c.Extensions.Select(ext => (ext, c))))
        {
            if (_engineFactories.TryAdd(extension, contributor.CreateEngine))
            {
                continue;
            }

            _logger.LogWarning(
                "Two engine contributors claim '.{Extension}' — keeping the first, ignoring {Contributor}",
                extension, contributor.GetType().Name);
        }

        _orchestrator.FadeStarted += OnFadeStarted;
        _orchestrator.FadeCompleted += OnFadeCompleted;

        _messageBus.Subscribe<CrossfadeSettingsChangedEvent>(OnCrossfadeSettingsChanged);
        _messageBus.Subscribe<AudioOutputDeviceChangedEvent>(OnAudioOutputDeviceChanged);

        _positionTimer = new Timer(_ => CheckCrossfadeThreshold(), null,
            TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(100));
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_isDisposed)
            {
                return;
            }

            _isDisposed = true;
        }

        // Wait for any in-flight position tick to finish before tearing down the orchestrator and engines it
        // reads. CheckCrossfadeThreshold bails on _isDisposed (now set), so no new tick does work; but one that
        // already passed that check is mid-callback — reading engine state, maybe calling _orchestrator.Begin.
        // Timer.Dispose(WaitHandle) signals only once no callback is running, so the teardown below can't race
        // it. Safe from deadlock: the callback re-takes _lock only for its snapshot, which Dispose has released.
        using var timerDisposed = new ManualResetEvent(false);
        _positionTimer.Dispose(timerDisposed);
        timerDisposed.WaitOne();

        _orchestrator.FadeStarted -= OnFadeStarted;
        _orchestrator.FadeCompleted -= OnFadeCompleted;
        _orchestrator.Dispose();

        Stop();
    }

    // CS0067: the router is the outermost engine. It subscribes to the inner engines' events and turns
    // them into bus events (MediaPlayerStateChangedEvent and friends) rather than re-raising them, so its
    // own three stay silent - they exist only because IMediaPlayerEngine, the interface it uses to talk to
    // those inner engines, declares them.
#pragma warning disable CS0067
    public event EventHandler<TrackId>? PlaybackFinished;
    public event EventHandler<PlayerState>? StateChanged;
    public event EventHandler<(float Position, TimeSpan Duration)>? PositionChanged;
#pragma warning restore CS0067

    public PlayerState State
    {
        get
        {
            lock (_lock)
            {
                return _activeEngine?.State ?? PlayerState.NoMedia;
            }
        }
    }

    public TimeSpan Duration
    {
        get
        {
            lock (_lock)
            {
                return _activeEngine?.Duration ?? TimeSpan.Zero;
            }
        }
    }

    public bool IsSeeking
    {
        get
        {
            lock (_lock)
            {
                return _activeEngine?.IsSeeking ?? false;
            }
        }
    }

    public float Position
    {
        get
        {
            lock (_lock)
            {
                return _activeEngine?.Position ?? 0f;
            }
        }
        set
        {
            IMediaPlayerEngine? engine;
            lock (_lock)
            {
                engine = _activeEngine;
            }

            if (engine == null)
            {
                return;
            }

            _bridge.PrepareSeek();
            engine.Position = value;
            _bridge.NotifySeek();
            lock (_lock)
            {
                _lastSeekUtc = _utcNow();
            }
        }
    }

    public float Volume
    {
        get
        {
            lock (_lock)
            {
                return _userVolume;
            }
        }
        set
        {
            float effective;
            lock (_lock)
            {
                // Clamp here, in the layer that owns the device: the user volume is a 0–1 scale and the
                // bridge expects it in range. This makes the invariant structural for every caller — the
                // UI slider, Remote Web, the MCP assistant, any future client — rather than relying on
                // each one to bound its own input (the slider's range was previously the only guard).
                _userVolume = Math.Clamp(value, 0f, 1f);
                effective = EffectiveVolumeLocked();
            }

            _bridge.Volume = effective;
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
            float effective;
            lock (_lock)
            {
                _isMuted = value;
                effective = EffectiveVolumeLocked();
            }

            // Mute is the master output gain on the shared bridge, not a per-engine flag — it must
            // survive track/engine swaps and apply to both sides of a crossfade.
            _bridge.Volume = effective;
        }
    }

    public void Load(ITrack track)
    {
        _orchestrator.Cancel();

        IMediaPlayerEngine? prevEngine;
        IMediaPlayerEngine? prevNext;
        lock (_lock)
        {
            prevNext = _orchestrator.NextEngine;
            prevEngine = _activeEngine;
            _activeEngine = null;
            _pendingNextTrack = null;
        }

        _orchestrator.ClearNext();
        _bridge.SetPrimary(null);
        _bridge.ClearFade();
        // Discard the previous track's already-rendered tail from the sink's ring buffer before the new
        // provider's audio is pushed; without this, swapping tracks plays a brief blip of the old track
        // (most audible on the retro engine, which renders well ahead). Mirrors the flush in Stop().
        _bridge.Flush();

        var newEngine = CreateEngineFor(track.FilePath);
        _logger.LogInformation("Routing: Load '{Ext}' (prev={Prev}) via {Engine}",
            Path.GetExtension(track.FilePath), prevEngine?.GetType().Name ?? "none", newEngine.GetType().Name);
        Subscribe(newEngine);

        lock (_lock)
        {
            _activeEngine = newEngine;
            _activeTrack = track;
        }

        _orchestrator.SetCurrent(newEngine);

        // Clear the previous track's warning BEFORE handing the track over, not after. The engine reports
        // its own reasons for not playing — a missing file, a decoder this install lacks — from inside
        // Load, so a clear issued afterwards would wipe the very warning this track just raised.
        PublishDummyState(newEngine, track);
        newEngine.Load(Resolve(track));

        if (newEngine is IPcmProviderEngine pce)
        {
            _bridge.SetPrimary(pce.Provider);
        }

        foreach (var e in new HashSet<IMediaPlayerEngine?>
                 {
                     prevEngine,
                     prevNext
                 })
        {
            if (e == null || e == newEngine)
            {
                continue;
            }

            Teardown(e);
        }
    }

    public void Play()
    {
        IMediaPlayerEngine? engine;
        lock (_lock)
        {
            engine = _activeEngine;
        }

        _logger.LogInformation("Routing: Play (engine {Engine})", engine?.GetType().Name ?? "none");
        _bridge.Play();
        engine?.Play();
    }

    public void Pause()
    {
        IMediaPlayerEngine? engine;
        lock (_lock)
        {
            engine = _activeEngine;
        }

        engine?.Pause();
        _bridge.Pause();
    }

    public void Stop()
    {
        _orchestrator.Cancel();

        IMediaPlayerEngine? prevEngine;
        IMediaPlayerEngine? prevNext;
        lock (_lock)
        {
            _logger.LogInformation("Routing: Stop (engine {Engine})", _activeEngine?.GetType().Name ?? "none");
            prevNext = _orchestrator.NextEngine;
            prevEngine = _activeEngine;
            _activeEngine = null;
            _activeTrack = null;
            _pendingNextTrack = null;
        }

        _orchestrator.ClearNext();
        _bridge.SetPrimary(null);
        _bridge.ClearFade();
        // Flush the rendered tail out of the sink (else a resume plays a stale blip), then idle the
        // pipeline: with no provider it would otherwise stay Playing pumping silence. Flush while still
        // Playing (stable), then Pause returns it to its init rest state; the next Play() resumes it.
        _bridge.Flush();
        _bridge.Pause();

        foreach (var e in new HashSet<IMediaPlayerEngine?>
                 {
                     prevEngine,
                     prevNext
                 })
        {
            if (e == null)
            {
                continue;
            }

            Teardown(e);
        }

        PublishDummyState(null, null);
    }

    public void PreloadNextTrack(ITrack? track)
    {
        // A crossfade in flight owns the next slot (it's the engine fading in) and _pendingNextTrack
        // (the track being advanced to). Re-pointing either now — e.g. the user toggled play mode
        // mid-fade — would swap the fade provider out from under the ramp and silence the mix. Leave
        // it; the service re-preloads via OnTransitionCompleted once the fade finishes.
        if (_orchestrator.IsActive)
        {
            return;
        }

        // Always preroll the next track — a gapless advance is an instant (zero-length) swap
        // to this prerolled engine, so the slot must be populated whether or not crossfade is on.
        if (track == null)
        {
            var staleNext = _orchestrator.NextEngine;
            _orchestrator.ClearNext();
            _bridge.ClearFade();
            lock (_lock)
            {
                _pendingNextTrack = null;
            }

            if (staleNext != null)
            {
                Teardown(staleNext);
            }

            return;
        }

        lock (_lock)
        {
            _pendingNextTrack = track;
        }

        // The engine this preroll displaces (the previous next, populated under the old play mode when
        // the user just switched mode mid-track). It must be torn down: left subscribed, a stray
        // PlaybackFinished from it reaches OnEnginePlaybackFinished — which doesn't filter by sender —
        // and triggers a spurious swap/stop that silences the live track until the next manual change.
        // Outside an active fade (guarded above) NextEngine never aliases the active engine, so this is
        // always safe to tear down.
        var displacedNext = _orchestrator.NextEngine;

        var engine = CreateEngineFor(track.FilePath);
        Subscribe(engine);
        engine.Load(Resolve(track));

        if (engine is IPcmProviderEngine pce)
        {
            _bridge.SetFade(pce.Provider);
        }

        _orchestrator.SetNext(engine);

        if (displacedNext != null)
        {
            Teardown(displacedNext);
        }
    }

    public void CommitCrossfade()
    {
        _orchestrator.ForceComplete();
    }

    // The gain actually driven onto the bridge: the user's level, or silence while muted.
    // Caller must hold _lock.
    private float EffectiveVolumeLocked()
        => _isMuted ? 0f : _userVolume;

    // Tracks carry a pool-relative FilePath. Resolve to an absolute path only here, at the
    // moment of playback, wrapping the track so the per-format engine opens the real file.
    private ITrack Resolve(ITrack track)
    {
        var absolutePath = _mediaPoolService.ResolvePath(track);
        return absolutePath == track.FilePath ? track : new ResolvedTrack(track, absolutePath);
    }

    // Reports whether the engine that just became active is the silent dummy fallback (no engine
    // registered for the track's type), so the transport can warn the user and clear the warning the
    // instant a real engine takes over. PublishSync keeps these state changes ordered on the audio
    // thread, so a rapid unsupported->supported switch can't leave a stale warning showing — and a
    // engine that goes on to fail for its own reason (a missing decoder) publishes the same event, so
    // this load-time clear is what stops that warning outliving the track it belongs to.
    private void PublishDummyState(IMediaPlayerEngine? engine, ITrack? track)
    {
        var isFallback = engine is DummyMediaPlayerEngine;
        var trackType = isFallback && track is not null
            ? GetPlaybackExtension(track.FilePath).ToLowerInvariant()
            : string.Empty;
        _messageBus.PublishSync(new PlaybackWarningEvent(
            isFallback ? PlaybackWarningKind.NoEngine : PlaybackWarningKind.None, trackType));
    }

    private IMediaPlayerEngine CreateEngineFor(string filePath)
    {
        var ext = GetPlaybackExtension(filePath);
        if (_engineFactories.TryGetValue(ext, out var factory))
        {
            return factory();
        }

        // Network streams (e.g. podcast enclosures) may carry no usable extension in the URL.
        // GStreamer's playbin auto-detects the container, so route them to the mp3 engine.
        if (IsHttpUri(filePath, out _) && _engineFactories.TryGetValue("mp3", out var streamFactory))
        {
            return streamFactory();
        }

        _logger.LogWarning("No engine registered for '.{Extension}' — falling back to DummyMediaPlayerEngine", ext);
        return new DummyMediaPlayerEngine();
    }

    // The enclosure URL is the FilePath for streamed tracks; take the extension from the URI
    // path so a query string (…/episode.mp3?token=…) doesn't defeat the engine lookup.
    private static string GetPlaybackExtension(string filePath)
        => IsHttpUri(filePath, out var uri)
            ? Path.GetExtension(uri.AbsolutePath).TrimStart('.')
            : Path.GetExtension(filePath).TrimStart('.');

    private static bool IsHttpUri(string filePath, out Uri uri)
    {
        if (Uri.TryCreate(filePath, UriKind.Absolute, out var parsed) && parsed.Scheme is "http" or "https")
        {
            uri = parsed;
            return true;
        }

        uri = null!;
        return false;
    }

    private void Subscribe(IMediaPlayerEngine engine)
    {
        engine.PlaybackFinished += OnEnginePlaybackFinished;
        engine.StateChanged += OnEngineStateChanged;
        engine.PositionChanged += OnEnginePositionChanged;
    }

    private void Unsubscribe(IMediaPlayerEngine engine)
    {
        engine.PlaybackFinished -= OnEnginePlaybackFinished;
        engine.StateChanged -= OnEngineStateChanged;
        engine.PositionChanged -= OnEnginePositionChanged;
    }

    private void Teardown(IMediaPlayerEngine? engine)
    {
        if (engine is null)
        {
            return;
        }

        Unsubscribe(engine);
        engine.Stop();
        (engine as IDisposable)?.Dispose();
    }

    private void CheckCrossfadeThreshold()
    {
        ITrack? track;
        IMediaPlayerEngine? engine;
        float userVol;

        lock (_lock)
        {
            if (_isDisposed)
            {
                return;
            }

            track = _activeTrack;
            engine = _activeEngine;
            userVol = EffectiveVolumeLocked();
        }

        if (engine == null || track == null || engine.State != PlayerState.Playing || engine.IsSeeking)
        {
            return;
        }

        var duration = engine.Duration;

        if (_orchestrator.IsActive
            || !_orchestrator.HasNext
            || !_crossfadeSettings.WillCrossfade(duration))
        {
            return;
        }

        // A fade mixes two streams into one block, which is only meaningful if both are in the same format.
        // Following the source means consecutive tracks can genuinely differ (a 44.1 kHz rip into a 96 kHz
        // master), and there is no honest way to blend them without resampling one — so decline the fade and
        // let the track run to its end, where the gapless zero-length swap takes over and the bridge
        // reconfigures to the incoming rate. Silently skipping a fade is the mild outcome; mixing mismatched
        // blocks would be a burst of noise at the wrong pitch.
        if (!CanFadeBetween(engine, _orchestrator.NextEngine))
        {
            return;
        }

        var threshold = Math.Max(_crossfadeSettings.DurationSeconds, 1.0);
        var durationSeconds = duration.TotalSeconds;
        var pos = engine.Position;
        var remainingSeconds = durationSeconds * (1.0 - pos / 100.0);

        if (remainingSeconds <= threshold)
        {
            _logger.LogInformation(
                "Routing: crossfade threshold hit — pos={Pos:F1}% dur={Dur:F1}s remaining={Rem:F1}s threshold={Thr:F1}s",
                pos, durationSeconds, remainingSeconds, threshold);
            _orchestrator.Begin(userVol, _crossfadeSettings.DurationSeconds);
        }
    }

    // Whether two engines' live streams can be mixed together. Only PCM-provider engines reach the mix at
    // all, and a provider that has not prerolled yet reports an invalid format — treated as "can't tell, so
    // don't risk it", which costs one skipped fade on a track whose decoder was slow to start.
    private static bool CanFadeBetween(IMediaPlayerEngine outgoing, IMediaPlayerEngine? incoming)
    {
        if (outgoing is not IPcmProviderEngine { Provider: { } outgoingProvider }
            || incoming is not IPcmProviderEngine { Provider: { } incomingProvider })
        {
            return false;
        }

        var outgoingFormat = outgoingProvider.Format;
        var incomingFormat = incomingProvider.Format;

        return outgoingFormat.IsValid && incomingFormat.IsValid && outgoingFormat == incomingFormat;
    }

    private void OnFadeStarted(IMediaPlayerEngine incomingEngine)
    {
        ITrack? incomingTrack;
        lock (_lock)
        {
            _logger.LogInformation(
                "Routing: fade started {Outgoing} -> {Incoming} (track '{Track}')",
                _activeEngine?.GetType().Name ?? "none", incomingEngine.GetType().Name,
                _pendingNextTrack?.Name ?? "none");
            _activeEngine = incomingEngine;
            _activeTrack = _pendingNextTrack;
            incomingTrack = _pendingNextTrack;
        }

        PublishDummyState(incomingEngine, incomingTrack);
    }

    private void OnFadeCompleted(IMediaPlayerEngine outgoingEngine)
    {
        _logger.LogInformation("Routing: fade completed, tearing down outgoing {Outgoing}",
            outgoingEngine.GetType().Name);
        Teardown(outgoingEngine);

        float userVol;
        lock (_lock)
        {
            _pendingNextTrack = null;
            userVol = EffectiveVolumeLocked();
        }

        _bridge.Volume = userVol;
        _messageBus.Publish(new TransitionCompletedEvent());
    }

    private void OnEnginePlaybackFinished(object? sender, TrackId trackId)
    {
        // A flushing seek can momentarily surface an end-of-stream before playback resumes at
        // the new position; treating that as a real finish advances the track (and, back-to-back,
        // wedges the pipeline). Ignore any finish that lands within the seek-settle window.
        DateTime lastSeekUtc;
        lock (_lock)
        {
            lastSeekUtc = _lastSeekUtc;
        }

        if ((_utcNow() - lastSeekUtc).TotalMilliseconds < SeekSettleMs)
        {
            _logger.LogInformation("Routing: ignoring PlaybackFinished within seek-settle window");
            return;
        }

        _logger.LogInformation(
            "Routing: engine PlaybackFinished — sender={Sender} active={Active} orchestratorActive={OActive} hasNext={HasNext}",
            sender?.GetType().Name ?? "null", sender == _activeEngine, _orchestrator.IsActive, _orchestrator.HasNext);

        // A fade was already in flight when the stream ended — let it finish the swap.
        if (_orchestrator.IsActive)
        {
            _orchestrator.ForceComplete();
            return;
        }

        // Gapless advance: instant (zero-length) swap to the prerolled next engine.
        if (_orchestrator.HasNext)
        {
            float userVol;
            lock (_lock)
            {
                userVol = EffectiveVolumeLocked();
            }

            _orchestrator.Begin(userVol, 0);
            return;
        }

        // Nothing prerolled — the service decides whether to repeat or stop.
        _messageBus.Publish(new PlaybackEndedEvent());
    }

    private void OnEngineStateChanged(object? sender, PlayerState state)
    {
        IMediaPlayerEngine? active;
        lock (_lock)
        {
            active = _activeEngine;
        }

        if (sender == active)
        {
            _messageBus.PublishSync(new MediaPlayerStateChangedEvent(state));
        }
    }

    private void OnEnginePositionChanged(object? sender, (float Position, TimeSpan Duration) args)
    {
        ITrack? track;
        IMediaPlayerEngine? active;
        lock (_lock)
        {
            track = _activeTrack;
            active = _activeEngine;
        }

        if (sender == active && track != null)
        {
            _messageBus.Publish(new MediaEngineTrackPositionChangedEvent(track.Id, args.Position, args.Duration));
        }
    }

    private void OnAudioOutputDeviceChanged(AudioOutputDeviceChangedEvent e)
    {
        _bridge.SetOutputDevice(e.SinkName);
    }

    private void OnCrossfadeSettingsChanged(CrossfadeSettingsChangedEvent e)
    {
        // Only flip the flag. The next track stays prerolled (gapless still needs it for the
        // instant swap) and CheckCrossfadeThreshold reads Enabled to gate timer-driven fades;
        // any fade already in flight finishes naturally.
        _crossfadeSettings.Apply(e.Enabled, e.DurationSeconds);
    }

    private sealed class ResolvedTrack(ITrack inner, string filePath) : ITrack
    {
        public TrackId Id => inner.Id;
        public SourceId SourceId => inner.SourceId;
        public string Name => inner.Name;
        public int Index => inner.Index;
        public int DiscNumber => inner.DiscNumber;
        public TimeSpan Duration => inner.Duration;
        public string FilePath => filePath;
        public int SubsongIndex => inner.SubsongIndex;
    }
}